using Microsoft.Build.Evaluation;
using Microsoft.CodeAnalysis.CSharp;
using NetJs.Translator;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodeAnalysisProject = Microsoft.CodeAnalysis.Project;
using MsBuildProject = Microsoft.Build.Evaluation.Project;

namespace NetJs.Compiler
{
    public partial class ProjectWrapper
    {
        public Task<IProject?> LoadDependency(string? projectName, string? packageName)
        {
            return $"Loading project \"{projectName}\"/\"{packageName}\"".Profile(() =>
            {
                Microsoft.CodeAnalysis.Project? codeAnalysisProject = null;
                string? targetFramework = null;
                if (!string.IsNullOrWhiteSpace(projectName))
                {
                    codeAnalysisProject = FindProjectByName(projectName, out targetFramework);
                    if (codeAnalysisProject == null && !projectName.StartsWith(Constants.ProjectName + ".", StringComparison.OrdinalIgnoreCase))
                    {
                        codeAnalysisProject = FindProjectByName($"{Constants.ProjectName}.{projectName}", out targetFramework);
                    }
                }
                else if (!string.IsNullOrWhiteSpace(packageName))
                {
                    codeAnalysisProject = FindProjectByPackageName(packageName, out targetFramework);
                }

                if (codeAnalysisProject?.FilePath == null)
                {
                    //Null dependency is allowed in release mode because we more likely use the same project.asset.json from debug configuration. 
                    //For example in NetJs.System.Net.Sockets
                    //<ProjectReference Include="$(NewLibrariesProjectRoot)System.Console\NetJs.System.Console.csproj" Condition="'$(Configuration)' == 'Debug'" />
                    if (GetConfiguration().Equals("Debug", StringComparison.InvariantCultureIgnoreCase))
                        throw new FileNotFoundException($"Could not locate project for projectName='{projectName}', packageName='{packageName}'.");
                    return Task.FromResult<IProject?>(null);
                }

                var buildP = GetCleanBuildProperties();
                if (targetFramework != null)
                {
                    buildP ??= new();
                    buildP["TargetFramework"] = targetFramework;
                }
                var msBuildProject = GetOrLoadMsBuildProject(codeAnalysisProject.FilePath, buildP);

                return Task.FromResult<IProject?>(new ProjectWrapper(msWorkspace, projectCollection, codeAnalysisProject, msBuildProject, buildP));
            });
        }

        private Microsoft.CodeAnalysis.Project? FindProjectByName(string name, out string tfm)
        {
            var matchingProjects = msWorkspace.CurrentSolution.Projects
                .Where(f =>
                    f.AssemblyName.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                    f.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                    GetBaseProjectName(f.Name).Equals(name, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matchingProjects.Count > 0)
            {
                return SelectHighestTfmProject(matchingProjects, out tfm);
            }

            tfm = null!;
            return null;
        }


        ProjectCollection? tempCollection;
        private Dictionary<string, (Microsoft.CodeAnalysis.Project Project, string Tfm)>? packageProjectCache;

        private Microsoft.CodeAnalysis.Project? FindProjectByPackageName(string packageName, out string tfm)
        {
            if (packageProjectCache == null)
            {
                lock (typeof(ProjectWrapper))
                {
                    packageProjectCache = new Dictionary<string, (Microsoft.CodeAnalysis.Project, string)>(StringComparer.OrdinalIgnoreCase);
                    var cleanBuildP = GetCleanBuildProperties();
                    tempCollection = new ProjectCollection(cleanBuildP);

                    var projectsByPath = msWorkspace.CurrentSolution.Projects
                        .Where(p => !string.IsNullOrEmpty(p.FilePath))
                        .GroupBy(p => p.FilePath!, StringComparer.OrdinalIgnoreCase);

                    foreach (var group in projectsByPath)
                    {
                        var msbProject = tempCollection.LoadProject(group.Key);
                        var packageId = msbProject.GetPropertyValue("PackageId");

                        if (string.IsNullOrWhiteSpace(packageId))
                            continue;

                        Microsoft.CodeAnalysis.Project selectedProject;
                        string selectedTfm;

                        if (group.Count() == 1)
                        {
                            var singleTfm = msbProject.GetPropertyValue("TargetFramework");
                            if (string.IsNullOrWhiteSpace(singleTfm))
                            {
                                var multiTfms = msbProject.GetPropertyValue("TargetFrameworks")
                                    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                                singleTfm = OrderTfmsOldestToNewest(multiTfms)?.LastOrDefault();
                            }

                            selectedTfm = !string.IsNullOrWhiteSpace(singleTfm)
                                ? singleTfm.Trim()
                                : throw new InvalidOperationException($"Cannot evaluate TargetFramework for {group.Key}");

                            selectedProject = group.Single();
                        }
                        else
                        {
                            selectedProject = SelectHighestTfmProject(group, out selectedTfm);
                        }

                        packageProjectCache[packageId.Trim()] = (selectedProject, selectedTfm);
                    }
                }
            }

            if (packageProjectCache.TryGetValue(packageName, out var match))
            {
                tfm = match.Tfm;
                return match.Project;
            }

            if (!packageName.StartsWith(Constants.ProjectName + "."))
            {
                if (packageProjectCache.TryGetValue(Constants.ProjectName + "." + packageName, out var match2))
                {
                    tfm = match2.Tfm;
                    return match2.Project;
                }
            }

            tfm = null!;
            return null;
        }

        private Microsoft.CodeAnalysis.Project SelectHighestTfmProject(
                IEnumerable<Microsoft.CodeAnalysis.Project> candidates,
                out string tfm)
        {
            var res = candidates
                .Select(p =>
                {
                    var extractedTfm = ExtractTfmFromRoslynProject(p);
                    return new
                    {
                        Project = p,
                        Key = ParseTfmSortKey(extractedTfm),
                        TFM = extractedTfm
                    };
                })
                .OrderByDescending(x => x.Key.Rank)
                .ThenByDescending(x => x.Key.Version)
                .ThenByDescending(x => x.Key.Platform)
                .First();

            tfm = res.TFM;
            return res.Project;
        }

        // Strips Roslyn's multi-target suffix, e.g., "ReverseMarkdown (net10.0)" -> "ReverseMarkdown"
        private static string GetBaseProjectName(string roslynProjectName)
        {
            var parenIndex = roslynProjectName.LastIndexOf(" (", StringComparison.Ordinal);
            return parenIndex > 0 && roslynProjectName.EndsWith(")", StringComparison.Ordinal)
                ? roslynProjectName[..parenIndex]
                : roslynProjectName;
        }

        private static string? ExtractTfmFromParseOptions(Microsoft.CodeAnalysis.Project project)
        {
            if (project.ParseOptions is not CSharpParseOptions csharpOptions)
                return null;

            var symbols = csharpOptions.PreprocessorSymbolNames.ToHashSet(StringComparer.Ordinal);

            // Check for platform suffix (e.g., BROWSER, WINDOWS, ANDROID, IOS)
            string platformSuffix = string.Empty;
            if (symbols.Contains("BROWSER")) platformSuffix = "-browser";
            else if (symbols.Contains("WINDOWS")) platformSuffix = "-windows";
            else if (symbols.Contains("ANDROID")) platformSuffix = "-android";
            else if (symbols.Contains("IOS")) platformSuffix = "-ios";

            // Modern .NET (NET5_0 through NET11_0+)
            for (int major = 15; major >= 5; major--)
            {
                if (symbols.Contains($"NET{major}_0"))
                    return $"net{major}.0{platformSuffix}";
            }

            // .NET Core App
            if (symbols.Contains("NETCOREAPP3_1")) return "netcoreapp3.1";
            if (symbols.Contains("NETCOREAPP3_0")) return "netcoreapp3.0";
            if (symbols.Contains("NETCOREAPP2_1")) return "netcoreapp2.1";

            // .NET Standard
            if (symbols.Contains("NETSTANDARD2_1")) return "netstandard2.1";
            if (symbols.Contains("NETSTANDARD2_0")) return "netstandard2.0";

            // .NET Framework
            if (symbols.Contains("NET481")) return "net481";
            if (symbols.Contains("NET48")) return "net48";
            if (symbols.Contains("NET472")) return "net472";
            if (symbols.Contains("NET462")) return "net462";

            return null;
        }

        private static string ExtractTfmFromRoslynProject(Microsoft.CodeAnalysis.Project project)
        {
            // MSBuildWorkspace names multi-targeted projects as "ProjectName (tfm)"
            int openParen = project.Name.LastIndexOf('(');
            int closeParen = project.Name.LastIndexOf(')');

            if (openParen >= 0 && closeParen > openParen)
            {
                return project.Name.Substring(openParen + 1, closeParen - openParen - 1).Trim();
            }

            //if (!string.IsNullOrEmpty(project.FilePath))
            //{
            //    var csProj = CsProjectInfo.GetProjectDefinition(project.FilePath);
            //    if (csProj?.TargetFramework != null)
            //        return csProj.TargetFramework;
            //    if (csProj?.TargetFrameworks != null)
            //        return OrderTfmsOldestToNewest(csProj.TargetFrameworks.Split(';')).Last();
            //}

            string? symbolTfm = ExtractTfmFromParseOptions(project);
            if (!string.IsNullOrEmpty(symbolTfm))
                return symbolTfm;

            return string.Empty;
            //// Fallback: check the parent directory of OutputFilePath (e.g., ...\bin\Debug\net8.0\MyLib.dll)
            //if (!string.IsNullOrEmpty(project.OutputFilePath))
            //{
            //    string? tfmDir = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(project.OutputFilePath));
            //    if (!string.IsNullOrEmpty(tfmDir))
            //        return tfmDir;
            //}

            return string.Empty;
        }


        private Dictionary<string, string>? GetCleanBuildProperties()
        {
            return buildProperties?
                .Where(e => !e.Key.Equals("TargetFramework", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(e => e.Key, e => e.Value);
        }

        private MsBuildProject GetOrLoadMsBuildProject(string filePath, IDictionary<string, string>? cleanBuildP) =>
            projectCollection.GetLoadedProjects(filePath).FirstOrDefault()
            ?? new MsBuildProject(filePath, cleanBuildP, null, projectCollection);

    }
}
