using Microsoft.Build.Evaluation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.MSBuild;
using NetJs.Translator;
using NuGet.Packaging;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CodeAnalysisProject = Microsoft.CodeAnalysis.Project;
using MsBuildProject = Microsoft.Build.Evaluation.Project;

namespace NetJs.Compiler
{
    public partial class ProjectWrapper : IProject
    {
        MSBuildWorkspace msWorkspace;
        ProjectCollection projectCollection;
        MsBuildProject msProject;
        CodeAnalysisProject caProject;
        IDictionary<string, string>? buildProperties;
        public CSharpCompilation? Compilation { get; }
        public string DirectoryPath => msProject.DirectoryPath;
        public string FullPath => msProject.FullPath;
        public string SDK => msProject.Xml.Sdk;
        public string BaseIntermediateOutputPath => Evaluate("BaseIntermediateOutputPath").First();//.Replace("\\", "/");
        public string IntermediateOutputPath => Evaluate("IntermediateOutputPath").First();//.Replace("\\", "/");
        public CompilationOptions? CompilationOptions => caProject.CompilationOptions;
        public ProjectWrapper(MSBuildWorkspace msWorkspace, ProjectCollection projectCollection, CodeAnalysisProject caProject, MsBuildProject project, IDictionary<string, string>? buildProperties)
        {
            this.msWorkspace = msWorkspace;
            this.projectCollection = projectCollection;
            this.caProject = caProject;
            this.msProject = project;
            this.buildProperties = buildProperties;
        }

        public IEnumerable<string> Evaluate(string propertyName, bool allItems = false)
        {
            var v = msProject.GetPropertyValue(propertyName);
            if (!string.IsNullOrEmpty(v))
                return [v];
            if (allItems)
            {
                var value = msProject.AllEvaluatedItems.Where(e => e.ItemType == propertyName);
                return value.Select(e => e.EvaluatedInclude);
            }
            else
            {
                var value = msProject.AllEvaluatedProperties.Where(e => e.Name == propertyName);
                return value.Select(e => e.EvaluatedValue);
            }
        }

        public string GetAssemblyName()
        {
            var aName = msProject.AllEvaluatedProperties.Last(e => e.Name == "AssemblyName").EvaluatedValue;
            //We may have override assembly name back to default for some libraries, beacuase of vs intelissense
            if (!aName.StartsWith(Constants.ProjectName))
            {
                aName = Constants.ProjectName + "." + aName;
            }
            return aName;
        }
        public string GetRootNamespace()
        {
            return msProject.AllEvaluatedProperties.Last(e => e.Name == "RootNamespace").EvaluatedValue;
        }
        public string GetOutputPath()
        {
            var result = msProject.AllEvaluatedProperties.Last(e => e.Name == "OutputPath").EvaluatedValue;
            //var tfm = GetTargetFramework();
            //if (!result.Contains(tfm))
            //{
            //    result = (result.EndsWith(Path.DirectorySeparatorChar) ? result : result + Path.DirectorySeparatorChar) + tfm;
            //}
            if (!Path.IsPathRooted(result))
                result = Path.Combine(msProject.DirectoryPath, result);
            return result;
        }
        public string GetConfiguration()
        {
            return msProject.AllEvaluatedProperties.Last(e => e.Name == "Configuration").EvaluatedValue;
        }
        public string GetPlatform()
        {
            return msProject.AllEvaluatedProperties.Last(e => e.Name == "Platform").EvaluatedValue;
        }
        string? updatedTargetFramework;
        public void UpgradeTargetFramework(string newTargetFramework)
        {
            updatedTargetFramework = newTargetFramework;
        }

        public string GetBaseTargetFramework()
        {
            string? framework = GetTargetFramework();
            if (framework.EndsWith("-browser"))
            {
                framework = framework.Split('-')[0];
            }
            return framework;
        }

        [return: NotNullIfNotNull(nameof(tfms))]
        public static IEnumerable<string>? OrderTfmsOldestToNewest(IEnumerable<string>? tfms)
        {
            return tfms
                ?.Select(raw => new { Raw = raw, Key = ParseTfmSortKey(raw) })
                .OrderBy(x => x.Key.Rank)
                .ThenBy(x => x.Key.Version)
                .ThenBy(x => x.Key.Platform)
                .Select(x => x.Raw);
        }

        private static (int Rank, Version Version, string Platform) ParseTfmSortKey(string tfm)
        {
            var clean = tfm.Replace(" ", string.Empty).Trim();
            var parts = clean.Split('-', 2);
            var baseTfm = parts[0].ToLowerInvariant();
            var platform = parts.Length > 1 ? parts[1].ToLowerInvariant() : string.Empty;

            // 1. .NET Standard (e.g., netstandard2.0 -> Rank 2, v2.0)
            if (baseTfm.StartsWith("netstandard"))
            {
                var verStr = baseTfm["netstandard".Length..];
                return (2, ParseVersion(verStr), platform);
            }

            // 2. .NET Core / .NET 5+ (has a dot, e.g., net6.0, net10.0, net11.0 -> Rank 3)
            if (baseTfm.StartsWith("net") && baseTfm.Contains('.'))
            {
                var verStr = baseTfm["net".Length..];
                return (3, ParseVersion(verStr), platform);
            }

            // 3. .NET Framework (no dot, e.g., net472 -> v4.7.2, net48 -> v4.8 -> Rank 1)
            if (baseTfm.StartsWith("net"))
            {
                var digits = Regex.Match(baseTfm["net".Length..], @"^\d+").Value;
                var ver = digits.Length switch
                {
                    2 => new Version(digits[0] - '0', digits[1] - '0'),
                    3 => new Version(digits[0] - '0', digits[1] - '0', digits[2] - '0'),
                    _ => new Version(0, 0)
                };
                return (1, ver, platform);
            }

            return (0, new Version(0, 0), platform);
        }

        private static Version ParseVersion(string v) =>
            Version.TryParse(v.Contains('.') ? v : $"{v}.0", out var parsed)
                ? parsed
                : new Version(0, 0);

        public string GetTargetFramework()
        {
            string? framework;
            //if (updatedTargetFramework != null)
            //{
            //    framework = updatedTargetFramework;
            //}
            //else
            //{
            if (!(buildProperties?.TryGetValue("TargetFramework", out framework) ?? false))
            {
                framework = msProject.AllEvaluatedProperties.LastOrDefault(e => e.Name == "TargetFramework")?.EvaluatedValue;
                if (framework == null)
                {
                    var wks = OrderTfmsOldestToNewest(msProject.AllEvaluatedProperties
                        .LastOrDefault(e => e.Name == "TargetFrameworks")
                        ?.EvaluatedValue
                        ?.Split(';'));
                    framework = wks?.LastOrDefault();
                }
                if (framework == null)
                {
                    framework = "net11.0";
                }
            }
            //}
            return framework;
        }

        public string GetPackageFramework()
        {
            if (buildProperties?.TryGetValue("PackageFramework", out var framework) ?? false)
            {
                return framework;
            }
            return GetBaseTargetFramework();
        }
        public NetJsBuildFlags GetBuildFlags()
        {
            var v = msProject.AllEvaluatedProperties.LastOrDefault(e => e.Name == nameof(NetJsBuildFlags))?.EvaluatedValue;
            Enum.TryParse<NetJsBuildFlags>(v, out var value);
            bool valueIsDefault = false;
            if (value == NetJsBuildFlags.None)
            {
                value = NetJsBuildFlags.Default;
                valueIsDefault = true;
            }
            if (value.HasFlag(NetJsBuildFlags.Module) && value.HasFlag(NetJsBuildFlags.Global))
            {
                throw new InvalidOperationException("Cannot enable both global and module at the same time");
            }
            //if (!value.HasFlag(NetJsBuildFlags.Module) && !value.HasFlag(NetJsBuildFlags.Global))
            //{
            value |= NetJsBuildFlags.Global;//Module not yet supported, we must use global for now
            //}
            if (valueIsDefault && GetConfiguration().Equals("Release", StringComparison.InvariantCultureIgnoreCase))
            {
                value |= NetJsBuildFlags.TrimAssemblies | NetJsBuildFlags.TrimAssembliesPartial;
            }
            //if (valueIsDefault && GetConfiguration().Equals("Debug", StringComparison.InvariantCultureIgnoreCase))
            //{
            //    value |= NetJsBuildFlags.ProfileTraceEntry;
            //}
            return value;
        }

        public IList<string> GetGlobalUsings()
        {
            IList<string> sourceFiles = new List<string>();

            //Already part of source files
            //foreach (var projectItem in msProject.AllEvaluatedItems.Where(i => i.ItemType == "Using"))
            //{
            //    sourceFiles.Add(projectItem.EvaluatedInclude);
            //}

            return sourceFiles;
        }

        public IList<string> GetSourceFiles()
        {
            IList<string> sourceFiles = new List<string>();

            foreach (var projectItem in msProject.AllEvaluatedItems.Where(i => i.ItemType == "Compile"))
            {
                if (projectItem.EvaluatedInclude.Contains(".NETCoreApp,"))
                    continue;
                if (Path.IsPathRooted(projectItem.EvaluatedInclude)) //check if it has volume label already
                    sourceFiles.Add(projectItem.EvaluatedInclude);
                else
                    sourceFiles.Add(Path.Join(msProject.DirectoryPath, projectItem.EvaluatedInclude));
            }

            //foreach (var projectItem in caProject.Documents)
            //{
            //    if (projectItem.FilePath == null)
            //        continue;
            //    if (sourceFiles.Contains(projectItem.FilePath))
            //        continue;
            //    if (Path.IsPathRooted(projectItem.FilePath)) //check if it has volume label already
            //        sourceFiles.Add(projectItem.FilePath);
            //    else
            //        sourceFiles.Add(Path.Join(msProject.DirectoryPath, projectItem.FilePath));
            //}

            //var platform = GetPlatform();
            //if (platform.Equals("AnyCPU", StringComparison.InvariantCultureIgnoreCase))
            //{
            //    platform = "";
            //}
            //else
            //{
            //    platform = "/" + platform;
            //}
            //Check for cs files like .NETCoreApp,Version=v10.0.AssemblyAttributes.cs
            var objectFolder = IntermediateOutputPath;
            if (!Path.IsPathRooted(objectFolder)) //check if it has volume label already
                objectFolder = Path.Join(msProject.DirectoryPath, objectFolder);
            if (Directory.Exists(objectFolder))
            {
                var csFiles = Directory.EnumerateFiles(objectFolder, "*.cs", SearchOption.TopDirectoryOnly);
                foreach (var c in csFiles)
                    if (!sourceFiles.Contains(c))
                        sourceFiles.Add(c);
            }

            //Check for source generated files
            var sourceGenOutputPath = Path.Combine(objectFolder, "generated");
            if (Directory.Exists(sourceGenOutputPath))
            {
                var csFiles = Directory.EnumerateFiles(sourceGenOutputPath, "*.cs", SearchOption.AllDirectories);
                foreach (var c in csFiles)
                    if (!sourceFiles.Contains(c))
                        sourceFiles.Add(c);
            }
            return sourceFiles;
        }

        public IList<string> GetContentFiles()
        {
            IList<string> sourceFiles = new List<string>();

            foreach (var projectItem in msProject.AllEvaluatedItems.Where(i => i.ItemType == "Content"))
            {
                if (projectItem.EvaluatedInclude.Contains(".NETCoreApp,"))
                    continue;
                if (Path.IsPathRooted(projectItem.EvaluatedInclude)) //check if it has volume label already
                    sourceFiles.Add(projectItem.EvaluatedInclude);
                else
                    sourceFiles.Add(Path.Join(msProject.DirectoryPath, projectItem.EvaluatedInclude));
            }
            foreach (var projectItem in msProject.AllEvaluatedItems.Where(i => i.ItemType == "None"))
            {
                if (projectItem.EvaluatedInclude.Contains(".NETCoreApp,"))
                    continue;
                var extension = Path.GetExtension(projectItem.EvaluatedInclude);
                if (extension == ".js" || extension == ".css" || extension == ".html")
                {
                    if (Path.IsPathRooted(projectItem.EvaluatedInclude))  //check if it has volume label already
                        sourceFiles.Add(projectItem.EvaluatedInclude);
                    else
                        sourceFiles.Add(Path.Join(msProject.DirectoryPath, projectItem.EvaluatedInclude));
                }
            }

            //var platform = GetPlatform();
            //if (platform.Equals("AnyCPU", StringComparison.InvariantCultureIgnoreCase))
            //{
            //    platform = "";
            //}
            //else
            //{
            //    platform = "/" + platform;
            //}
            var objectFolder = IntermediateOutputPath;
            if (!Path.IsPathRooted(objectFolder)) //check if it has volume label already
                objectFolder = Path.Join(msProject.DirectoryPath, objectFolder);
            //Check for css files scopedcss/bundle
            var sourceGenOutputPath = Path.Combine(objectFolder, "scopedcss");// $"{msProject.DirectoryPath}/obj{platform}/{GetConfiguration()}/{GetTargetFramework()}/scopedcss/bundle";
            if (Directory.Exists(sourceGenOutputPath))
            {
                var csFiles = Directory.EnumerateFiles(sourceGenOutputPath, "*.css", SearchOption.AllDirectories);
                sourceFiles.AddRange(csFiles);
            }

            return sourceFiles;
        }

        public IList<string> GetLinkerFiles()
        {
            IList<string> sourceFiles = new List<string>();

            foreach (var projectItem in msProject.AllEvaluatedItems.Where(i => i.ItemType == "ILLinkSubstitutionsXmls"))
            {
                if (projectItem.EvaluatedInclude.Contains(".NETCoreApp,"))
                    continue;
                if (Path.IsPathRooted(projectItem.EvaluatedInclude))  //check if it has volume label already
                    sourceFiles.Add(projectItem.EvaluatedInclude);
                else
                    sourceFiles.Add(Path.Join(msProject.DirectoryPath, projectItem.EvaluatedInclude));
            }

            return sourceFiles;
        }

        public IList<string> GetEmbeddedFiles()
        {
            IList<string> sourceFiles = new List<string>();

            foreach (var projectItem in msProject.AllEvaluatedItems.Where(i => i.ItemType == "EmbeddedResource"))
            {
                if (projectItem.EvaluatedInclude.Contains(".NETCoreApp,"))
                    continue;
                if (Path.IsPathRooted(projectItem.EvaluatedInclude))  //check if it has volume label already
                    sourceFiles.Add(projectItem.EvaluatedInclude);
                else
                    sourceFiles.Add(Path.Join(msProject.DirectoryPath, projectItem.EvaluatedInclude));
            }

            return sourceFiles;
        }

        public Dictionary<string, bool> GetSwitches()
        {
            var switches = new Dictionary<string, bool>(StringComparer.Ordinal);

            foreach (var item in msProject.GetItems("RuntimeHostConfigurationOption"))
            {
                string switchName = item.EvaluatedInclude;
                string rawValue = item.GetMetadataValue("Value");

                if (!string.IsNullOrEmpty(switchName) && bool.TryParse(rawValue, out bool isEnabled))
                {
                    switches[switchName] = isEnabled;
                }
            }
            return switches;
        }

        public bool? GetSwitch(string name)
        {
            foreach (var item in msProject.GetItems("RuntimeHostConfigurationOption"))
            {
                string switchName = item.EvaluatedInclude;
                if (name == switchName)
                {
                    string rawValue = item.GetMetadataValue("Value");

                    if (!string.IsNullOrEmpty(switchName) && bool.TryParse(rawValue, out bool isEnabled))
                    {
                        return isEnabled;
                    }
                }

            }
            return null;
        }

        public bool Build()
        {
            return msProject.Build();
        }
    }
}
