using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace NetJs.Translator
{
    public class CsProjectInfo
    {
        public string Path { get; set; } = default!;
        public string FileName { get; set; } = default!;
        public string Name => System.IO.Path.GetFileNameWithoutExtension(FileName);
        public string Folder => System.IO.Path.GetDirectoryName(FileName)!;
        public string Namespace { get; set; } = default!;
        public string? SDK { get; set; }
        public string? TargetFramework { get; set; }
        public string? TargetFrameworks { get; set; }
        public string AssemblyName { get; set; } = default!;
        public string PackageId { get; set; } = default!;

        public static CsProjectInfo? GetProjectDefinition(string path, int depth = 0)
        {
            if (depth > 10 || string.IsNullOrWhiteSpace(path))
                return null;

            string fullPath = System.IO.Path.GetFullPath(path);
            string? csprojFile = null;
            DirectoryInfo? currentDir = null;

            if (File.Exists(fullPath))
            {
                if (fullPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                    csprojFile = fullPath;

                currentDir = new FileInfo(fullPath).Directory;
            }
            else if (Directory.Exists(fullPath))
            {
                currentDir = new DirectoryInfo(fullPath);
            }

            if (currentDir == null)
                return null;

            csprojFile ??= currentDir.EnumerateFiles("*.csproj").FirstOrDefault()?.FullName;

            if (csprojFile != null)
            {
                var doc = XDocument.Load(csprojFile);
                var root = doc.Root;

                // Gather all MSBuild properties across Directory.Build.props, .csproj, and <Import> files
                var properties = CollectAllMsBuildProperties(csprojFile, root, currentDir);

                string defaultName = System.IO.Path.GetFileNameWithoutExtension(csprojFile);

                string projectName = System.IO.Path.GetFileNameWithoutExtension(csprojFile);

                string rawNamespace = GetPropertyOrDefault(properties, "RootNamespace") ?? projectName;
                string @namespace = ResolveMsBuildVariables(rawNamespace, properties) ?? projectName;

                string rawAssembly = GetPropertyOrDefault(properties, "AssemblyName") ?? projectName;
                string assembly = ResolveMsBuildVariables(rawAssembly, properties) ?? projectName;

                // Ensure $(AssemblyName) is populated in case <PackageId> references it
                properties["AssemblyName"] = assembly;

                string rawPackageId = GetPropertyOrDefault(properties, "PackageId") ?? assembly;
                string packageId = ResolveMsBuildVariables(rawPackageId, properties) ?? assembly;

                string? targetFramework = ResolveMsBuildVariables(GetPropertyOrDefault(properties, "TargetFramework"), properties);
                string? targetFrameworks = ResolveMsBuildVariables(GetPropertyOrDefault(properties, "TargetFrameworks"), properties);

                return new CsProjectInfo
                {
                    Path = currentDir.FullName.TrimEnd('/', '\\'),
                    FileName = csprojFile,
                    Namespace = @namespace,
                    TargetFramework = targetFramework,
                    TargetFrameworks = targetFrameworks,
                    SDK = root?.Attribute("Sdk")?.Value.Trim(),
                    AssemblyName = assembly,
                    PackageId = packageId
                };
            }

            if (currentDir.Parent == null)
                return null;

            return GetProjectDefinition(currentDir.Parent.FullName, depth + 1);
        }

        private static Dictionary<string, string> CollectAllMsBuildProperties(
            string csprojFile,
            XElement? csprojRoot,
            DirectoryInfo projectDir)
        {
            var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["MSBuildProjectDirectory"] = projectDir.FullName,
                ["MSBuildProjectName"] = System.IO.Path.GetFileNameWithoutExtension(csprojFile),
                ["MSBuildThisFileDirectory"] = projectDir.FullName + System.IO.Path.DirectorySeparatorChar,
                ["OS"] = OperatingSystem.IsWindows() ? "Windows_NT" : "Unix",
            };

            var visitedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Find ONLY the closest Directory.Build.props (MSBuild stops at the first match)
            string? closestProps = FindClosestFileAbove(projectDir, "Directory.Build.props");
            if (closestProps != null)
                LoadPropertiesFromFile(closestProps, properties, visitedFiles);

            // 2. Load properties and explicit <Import>s from the .csproj itself
            visitedFiles.Add(csprojFile);
            LoadPropertiesFromElement(csprojRoot, projectDir.FullName, properties, visitedFiles);

            // 3. Find ONLY the closest Directory.Build.targets
            string? closestTargets = FindClosestFileAbove(projectDir, "Directory.Build.targets");
            if (closestTargets != null)
                LoadPropertiesFromFile(closestTargets, properties, visitedFiles);

            return properties;
        }

        private static string? FindClosestFileAbove(DirectoryInfo? startDir, string fileName)
        {
            for (var dir = startDir; dir != null; dir = dir.Parent)
            {
                string candidate = System.IO.Path.Combine(dir.FullName, fileName);
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }


        private static void LoadPropertiesFromFile(
            string filePath,
            Dictionary<string, string> properties,
            HashSet<string> visitedFiles)
        {
            if (!File.Exists(filePath) || !visitedFiles.Add(filePath))
                return;

            try
            {
                var doc = XDocument.Load(filePath);
                string? baseDir = System.IO.Path.GetDirectoryName(filePath);
                if (baseDir != null)
                {
                    LoadPropertiesFromElement(doc.Root, baseDir, properties, visitedFiles);
                }
            }
            catch
            {
                // Ignore malformed XML or unreadable external files
            }
        }
        private static bool EvaluateCondition(string? condition, Dictionary<string, string> properties)
        {
            if (string.IsNullOrWhiteSpace(condition))
                return true;

            // Handle $([MSBuild]::IsOSPlatform('...'))
            var osPlatformMatch = Regex.Match(
                condition.Trim(),
                @"^(!?)\$\(\[MSBuild\]::IsOSPlatform\(\s*['""]([^'""]+)['""]\s*\)\)$",
                RegexOptions.IgnoreCase);

            if (osPlatformMatch.Success)
            {
                bool negate = osPlatformMatch.Groups[1].Value == "!";
                string platform = osPlatformMatch.Groups[2].Value.Trim();
                bool isMatch = OperatingSystem.IsOSPlatform(platform);
                return negate ? !isMatch : isMatch;
            }

            // Expand variables like $(OS) before comparing
            string expanded = ResolveMsBuildVariables(condition, properties, returnNullIfUnresolved: false) ?? condition;

            // Handle basic 'Left' == 'Right' and 'Left' != 'Right' comparisons
            var compareMatch = Regex.Match(expanded.Trim(), @"^['""]?([^'""=!]*)['""]?\s*(==|!=)\s*['""]?([^'""]*)['""]?$");
            if (compareMatch.Success)
            {
                string left = compareMatch.Groups[1].Value.Trim();
                string op = compareMatch.Groups[2].Value;
                string right = compareMatch.Groups[3].Value.Trim();

                bool equals = left.Equals(right, StringComparison.OrdinalIgnoreCase);
                return op == "==" ? equals : !equals;
            }

            // Default to true for complex expressions we don't parse
            return true;
        }

        private static void LoadPropertiesFromElement(
            XElement? root,
            string baseDir,
            Dictionary<string, string> properties,
            HashSet<string> visitedFiles)
        {
            if (root == null)
                return;

            string currentFileDir = baseDir + System.IO.Path.DirectorySeparatorChar;

            // Walk child nodes in document order so <Import> and <PropertyGroup> overrides follow MSBuild evaluation order
            foreach (var element in root.Elements())
            {
                string localName = element.Name.LocalName;

                if (localName.Equals("PropertyGroup", StringComparison.OrdinalIgnoreCase))
                {
                    if (!EvaluateCondition(element.Attribute("Condition")?.Value, properties))
                        continue;

                    foreach (var prop in element.Elements())
                    {
                        if (!EvaluateCondition(prop.Attribute("Condition")?.Value, properties))
                            continue;

                        string propName = prop.Name.LocalName;
                        string propValue = prop.Value.Trim();

                        propValue = propValue.Replace("$(MSBuildThisFileDirectory)", currentFileDir, StringComparison.OrdinalIgnoreCase);

                        // Expand variables (including self-references like $(TargetFrameworks)) BEFORE overwriting
                        propValue = ResolveMsBuildVariables(propValue, properties, returnNullIfUnresolved: false) ?? propValue;

                        properties[propName] = propValue;
                    }
                }
                else if (localName.Equals("Import", StringComparison.OrdinalIgnoreCase))
                {
                    string? projectAttr = element.Attribute("Project")?.Value.Trim();
                    if (string.IsNullOrWhiteSpace(projectAttr))
                        continue;

                    string expandedImportPath = projectAttr
                        .Replace("$(MSBuildThisFileDirectory)", currentFileDir, StringComparison.OrdinalIgnoreCase);

                    // Resolve any previously defined properties in the Import path (e.g., $(RepoRoot)\build\common.props)
                    expandedImportPath = ResolveMsBuildVariables(expandedImportPath, properties, returnNullIfUnresolved: false)
                        ?? expandedImportPath;

                    string normalizedPath = expandedImportPath
                        .Replace('\\', System.IO.Path.DirectorySeparatorChar)
                        .Replace('/', System.IO.Path.DirectorySeparatorChar);

                    try
                    {
                        string importFullPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir, normalizedPath));
                        LoadPropertiesFromFile(importFullPath, properties, visitedFiles);
                    }
                    catch
                    {
                        // Ignore invalid path characters if an unresolvable MSBuild token remains
                    }
                }
            }
        }

        private static string? GetPropertyOrDefault(Dictionary<string, string> properties, string key) =>
            properties.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value)
                ? value
                : null;

        private static string? ResolveMsBuildVariables(
            string? rawValue,
            Dictionary<string, string> properties,
            bool returnNullIfUnresolved = true)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                return null;

            string current = rawValue;
            var variableRegex = new Regex(@"\$\(([^()]+)\)");

            // Loop up to 10 times to resolve chained variables (e.g. $(TargetFrameworks) -> $(DefaultTfms) -> net8.0;net10.0)
            for (int i = 0; i < 10; i++)
            {
                bool replacedAny = false;

                string next = variableRegex.Replace(current, match =>
                {
                    string varName = match.Groups[1].Value.Trim();

                    if (properties.TryGetValue(varName, out string? varValue))
                    {
                        replacedAny = true;
                        return varValue;
                    }

                    string? envValue = Environment.GetEnvironmentVariable(varName);
                    if (!string.IsNullOrEmpty(envValue))
                    {
                        replacedAny = true;
                        return envValue;
                    }

                    return match.Value;
                });

                current = next;
                if (!replacedAny)
                    break;
            }

            // Do not return an unresolved variable string like "$(TargetFrameworks)"
            if (returnNullIfUnresolved && variableRegex.IsMatch(current))
                return null;

            return string.IsNullOrWhiteSpace(current) ? null : current.Trim();
        }
    }
}