using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyModel;
using Microsoft.Extensions.DependencyModel.Resolution;
using NetJs.Translator.CSharpToJavascript;
using NuGet.Common;
using NuGet.Configuration;
using NuGet.Frameworks;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.ProjectModel;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;
using NuGet.Versioning;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using YamlDotNet.Serialization;

namespace NetJs.Translator
{
    public class MetadataProvider
    {
        public MetadataProvider(Config config, string dotnetPath, string dotnetVersion, string sdkPath, string sdkVersion, string defaultTargetFramework, string dataFolder, string tempFolder, IDeserializer deserializer)
        {
            _config = config;
            DotnetPath = dotnetPath;
            DotnetVersion = dotnetVersion;
            SDKPath = sdkPath;
            SDKVersion = sdkVersion;
            this.dataFolder = dataFolder;
            this.tempFolder = tempFolder;
            this.deserializer = deserializer;
            this.defaultTargetFramework = defaultTargetFramework;
            this.defaultTargetFrameworkNumber = (int)double.Parse(defaultTargetFramework.Substring(3));
        }

        Config _config;
        string DotnetPath;
        string DotnetVersion;
        string SDKPath;
        string SDKVersion;
        string dataFolder;
        string tempFolder;
        string defaultTargetFramework;
        int defaultTargetFrameworkNumber;
        IDeserializer deserializer;
        public string LocalPackageCacheFolder => Path.Combine(dataFolder, "Packages");
        public void CleanPackageCache()
        {
            if (Directory.Exists(LocalPackageCacheFolder))
                Directory.Delete(LocalPackageCacheFolder, true);
        }

        LockFile GetLockFile(IProject project, out string content)
        {
            var projectAsset = Path.Combine(project.BaseIntermediateOutputPath, "project.assets.json");
            if (!Path.IsPathRooted(projectAsset))
                projectAsset = Path.Combine(project.DirectoryPath, projectAsset);
            if (!File.Exists(projectAsset))
            {
                if (!project.Build())
                    throw new InvalidOperationException($"Expected projectasset.json file not found at {projectAsset} and autobuild fails. Ensure that project restore has run.");
            }
            content = File.ReadAllText(projectAsset);
            var lockFileFormat = new LockFileFormat();
            var lockFile = lockFileFormat.Parse(content, "In Memory");
            return lockFile;
        }

        HashSet<string> addedReference = new();
        HashSet<string>? _package_not_exists_in_nuget_org_;
        async Task AddReference(IProject project, string refName, string? version = null, List<MetadataReference>? refs = null, List<string>? symbols = null, List<string>? staticWebAssets = null)
        {
            version = null;//Ignore the version for now
            if (refName == "System.Drawing")
                refName = "System.Drawing.Primitives";
            else if (refName == "System.Net")
                refName = "System.Net.Primitives";

            var netJsRefName = refName;
            if (!netJsRefName.StartsWith(Constants.ProjectName + "."))
            {
                netJsRefName = Constants.ProjectName + "." + netJsRefName;
            }

            if (!addedReference.Add(netJsRefName))
                return;

            string refPackageDll;
            string refPackageSymbolYaml;
            string? refPackagePackageYaml;
            string? staticWebAsset = null;
            if (_package_not_exists_in_nuget_org_ == null)
            {
                _package_not_exists_in_nuget_org_ = new HashSet<string>();
                if (File.Exists($"{dataFolder}{Path.DirectorySeparatorChar}_package_not_exists_in_nuget_org_.txt"))
                {
                    var pne = File.ReadAllText($"{dataFolder}{Path.DirectorySeparatorChar}_package_not_exists_in_nuget_org_.txt");
                    if (pne != null)
                    {
                        _package_not_exists_in_nuget_org_.AddRange(pne.Split('\r', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim()));
                    }
                }
            }

            void MarkPackageNotExistsInNugetOrg()
            {
                Console.WriteLine($"{refName} doesnt have a NetJs package yet. Skipped!");
                _package_not_exists_in_nuget_org_.Add(netJsRefName);
                File.WriteAllText($"{dataFolder}{Path.DirectorySeparatorChar}_package_not_exists_in_nuget_org_.txt", string.Join("\r\n", _package_not_exists_in_nuget_org_));
            }

            var settings = NuGet.Configuration.Settings.LoadDefaultSettings(null);
            string globalPackagesFolder = SettingsUtility.GetGlobalPackagesFolder(settings);

            var pathResolver = new VersionFolderPathResolver(globalPackagesFolder);
            var path = pathResolver.GetVersionListPath(netJsRefName);
            var versionsFound = Directory.Exists(path) ? Directory.EnumerateDirectories(path) : null;

            bool found = false;
            string? packageFolder = null;
            if (versionsFound != null && versionsFound.Any())
            {
                var versions = versionsFound.Select(e =>
                {
                    var ee = Path.GetFileName(e);
                    if (version == null || version == ee)
                        return NuGetVersion.Parse(ee);
                    return null;
                }).Where(e => e != null).ToList();
                if (versions.Count > 0)
                {
                    var latestVersion = versions.Max();
                    var packageIdentity = new PackageIdentity(netJsRefName, latestVersion);
                    packageFolder = pathResolver.GetInstallPath(packageIdentity.Id, packageIdentity.Version);
                    found = true;
                }
            }

            if (!found && !_package_not_exists_in_nuget_org_.Contains(netJsRefName))
            {
                const string sourceUrl = NuGetConstants.V3FeedUrl;
                var repository = Repository.Factory.GetCoreV3(sourceUrl);
                var resource = await repository.GetResourceAsync<FindPackageByIdResource>() ?? throw new InvalidOperationException();

                using var cacheContext = new SourceCacheContext();
                NuGetVersion? useVersion = null;
                if (version != null)
                {
                    useVersion = NuGetVersion.Parse(version);
                }
                else
                {
                    //Console.WriteLine($"Nuget get versions {netJsRefName}...");
                    var versions = await resource.GetAllVersionsAsync(
                        netJsRefName,
                        cacheContext,
                        NullLogger.Instance,
                        CancellationToken.None);

                    if (versions.Count() == 0)
                    {
                        MarkPackageNotExistsInNugetOrg();
                    }
                    else
                    {
                        NuGetVersion latestVersion = versions.Max()
                            ?? throw new InvalidOperationException($"No versions found for {netJsRefName} on nuget.org.");
                        //Console.WriteLine($"Nuget use version {latestVersion}!");
                        useVersion = latestVersion;
                    }
                }

                if (useVersion != null)
                {
                    var packageIdentity = new PackageIdentity(netJsRefName, useVersion);
                    if (GlobalPackagesFolderUtility.GetPackage(packageIdentity, globalPackagesFolder) == null)
                    {
                        var exists = await resource.DoesPackageExistAsync(
                            packageIdentity.Id,
                            packageIdentity.Version,
                            cacheContext,
                            NullLogger.Instance,
                            CancellationToken.None);
                        if (exists)
                        {
                            Console.WriteLine($"Nuget cache {netJsRefName}, {useVersion}");
                            using var packageStream = await GetPackageStreamAsync(resource, packageIdentity, cacheContext);

                            await GlobalPackagesFolderUtility.AddPackageAsync(
                                source: sourceUrl,
                                packageIdentity: packageIdentity,
                                packageStream: packageStream,
                                globalPackagesFolder: globalPackagesFolder,
                                parentId: Guid.Empty,
                                clientPolicyContext: null,
                                logger: NullLogger.Instance,
                                token: CancellationToken.None);
                            packageFolder = pathResolver.GetInstallPath(packageIdentity.Id, useVersion);

                            static async Task<MemoryStream> GetPackageStreamAsync(
                                FindPackageByIdResource resource,
                                PackageIdentity identity,
                                SourceCacheContext cache)
                            {
                                var stream = new MemoryStream();
                                bool success = await resource.CopyNupkgToStreamAsync(
                                    identity.Id,
                                    identity.Version,
                                    stream,
                                    cache,
                                    NullLogger.Instance,
                                    CancellationToken.None);

                                if (!success)
                                {
                                    await stream.DisposeAsync();
                                    throw new InvalidOperationException($"Failed to download {identity.Id} {identity.Version} from NuGet.");
                                }

                                stream.Position = 0;
                                return stream;
                            }
                        }
                        else
                        {
                            MarkPackageNotExistsInNugetOrg();
                        }
                    }

                }
            }
            if (found)
            {
                using var folderReader = new PackageFolderReader(packageFolder!);
                var nuspecReader = folderReader.NuspecReader;

                // Match the dependency group closest to your target framework (e.g., net11.0-browser)
                var targetFramework = NuGetFramework.Parse("net11.0-browser1.0");
                var dependencyGroups = nuspecReader.GetDependencyGroups().ToList();
                var nearestGroup = NuGetFrameworkUtility.GetNearest(dependencyGroups, targetFramework);

                if (nearestGroup != null)
                {
                    foreach (var dep in nearestGroup.Packages)
                    {
                        await AddReference(project, dep.Id, dep.VersionRange.MaxVersion?.Version.ToString(), refs, symbols, staticWebAssets);
                    }
                }
                refPackageDll = Directory.EnumerateFiles(packageFolder!, $"*{netJsRefName}.js.dll", SearchOption.AllDirectories).Single();
                refPackageSymbolYaml = Directory.EnumerateFiles(packageFolder!, $"*{netJsRefName}.Symbols.yaml", SearchOption.AllDirectories).Single();
                refPackagePackageYaml = Directory.EnumerateFiles(packageFolder!, $"*package.yaml", SearchOption.AllDirectories).SingleOrDefault();
                staticWebAsset = Path.Combine(packageFolder!, "staticwebassets");
                if (!Directory.Exists(staticWebAsset))
                    staticWebAsset = null;
            }
            else
            {
                string? refPackageFolder = null;
                bool TryCheckPackageFramework(string packageFramework)
                {
                    if (!packageFramework.EndsWith("-browser"))
                    {
                        packageFramework += "-browser";
                    }
                    refPackageFolder = $"{LocalPackageCacheFolder}{Path.DirectorySeparatorChar}{packageFramework}{Path.DirectorySeparatorChar}{netJsRefName}";
                    return Directory.Exists(refPackageFolder);
                }
                var packageFramework = project.GetPackageFramework();
                if (!TryCheckPackageFramework(packageFramework))
                {
                    int tryVersion = defaultTargetFrameworkNumber;
                    do
                    {
                        packageFramework = tryVersion == 4 ? "netstandard2.1" : tryVersion == 3 ? "netstandard2.0" : $"net{tryVersion}.0";
                        if (TryCheckPackageFramework(packageFramework))
                        {
                            break;
                        }
                        tryVersion--;
                    } while (tryVersion >= 3);
                }
                refPackageDll = $"{refPackageFolder}{Path.DirectorySeparatorChar}{netJsRefName}.js.dll";
                refPackageSymbolYaml = $"{refPackageFolder}{Path.DirectorySeparatorChar}{netJsRefName}.Symbols.yaml";
                refPackagePackageYaml = $"{refPackageFolder}{Path.DirectorySeparatorChar}package.yaml";
                //    if (!File.Exists(refPackageDll))
                //    {
                //        var packageFeedUrl = _config.InputPackageSource;// "https://raw.githubusercontent.com/sake402/NetJs/master/zpackages";
                //        var remoteUrl = $"{packageFeedUrl}/{packageFramework}/{netJsRefName}.package.zip";
                //        Console.WriteLine($"Downloading {remoteUrl}...");
                //        try
                //        {
                //            Stream zipStream;
                //            if (remoteUrl.StartsWith("http"))
                //                zipStream = await http.GetStreamAsync(remoteUrl);
                //            else
                //            {
                //                if (!File.Exists(remoteUrl))
                //                    throw new HttpRequestException("404");
                //                zipStream = new FileStream(remoteUrl, FileMode.Open, FileAccess.Read);
                //            }
                //            Console.WriteLine($"Extracting...");
                //            using (ZipArchive archive = new ZipArchive(zipStream, ZipArchiveMode.Read))
                //            {
                //                if (!Directory.Exists(refPackageFolder))
                //                    Directory.CreateDirectory(refPackageFolder);
                //                archive.ExtractToDirectory(refPackageFolder);
                //            }
                //        }
                //        catch (HttpRequestException ex)
                //        {
                //            Console.WriteLine($"{refName} doesnt have a NetJs package yet. Skipped!");
                //            if (ex.Message.Contains("404"))
                //            {
                //                //Creaate a dummy empty place model file to prevent further download attempt
                //                if (!Directory.Exists(refPackageFolder))
                //                    Directory.CreateDirectory(refPackageFolder);
                //                var fdll = File.Create(refPackageDll);
                //                fdll.Flush();
                //                fdll.Close();
                //                var fyaml = File.Create(refPackageSymbolYaml);
                //                fyaml.Flush();
                //                fyaml.Close();
                //            }
                //            return;
                //        }
                //    }
            }
            if (File.Exists(refPackagePackageYaml))
            {
                var yaml = File.ReadAllText(refPackagePackageYaml);
                var model = deserializer.Deserialize<PackageModel>(yaml);
                if (model.Dependencies != null)
                {
                    foreach (var package in model.Dependencies)
                    {
                        var dpackage = package;
                        if (dpackage.Name.EndsWith(".js"))
                            dpackage.Name = Path.GetFileNameWithoutExtension(dpackage.Name);
                        if (dpackage.Name.StartsWith(Constants.ProjectName + "."))
                            dpackage.Name = dpackage.Name.Substring((Constants.ProjectName + ".").Length);
                        await AddReference(project, dpackage.Name, dpackage.Version, refs, symbols);
                    }
                }
            }
            if (File.Exists(refPackageDll))
            {
                if (refs != null)
                {
                    var fi = new FileInfo(refPackageDll);
                    if (fi.Length > 0)
                        refs.Add(MetadataReference.CreateFromFile(refPackageDll));
                }
            }
            else
            {
                Console.WriteLine($"No metadata file \"{refPackageDll}\"!");
            }
            if (File.Exists(refPackageSymbolYaml))
            {
                if (symbols != null)
                {
                    var fi = new FileInfo(refPackageSymbolYaml);
                    if (fi.Length > 0)
                        symbols.Add(refPackageSymbolYaml);
                }
            }
            else
            {
                Console.WriteLine($"No symbol file \"{refPackageSymbolYaml}\"!");
            }
            if (staticWebAsset != null)
            {
                if (staticWebAssets != null)
                {
                    staticWebAssets.Add(staticWebAsset);
                }
            }
        }

        public async Task ImportPackagesToCache(IProject project, LockFile? projectAssetJson = null, LockFileTarget? target = null, List<MetadataReference>? refs = null, List<string>? symbols = null, List<string>? staticWebAssets = null)
        {
            addedReference.Clear();
            projectAssetJson ??= GetLockFile(project, out _);
            var dotnetFolder = Path.GetDirectoryName(DotnetPath);
            var localPackageCacheFolder = LocalPackageCacheFolder;
            if (!Directory.Exists(localPackageCacheFolder))
                Directory.CreateDirectory(localPackageCacheFolder);
            //Console.WriteLine($"Using Package Folder \"{localPackageCacheFolder}\"...");
            await AddReference(project, "System.Private.CoreLib", null, refs, symbols, staticWebAssets);
            await AddReference(project, "System.Private.Uri", null, refs, symbols, staticWebAssets);
            await AddReference(project, "System.Private.Xml", null, refs, symbols, staticWebAssets);
            await AddReference(project, "System.Private.Xml.Linq", null, refs, symbols, staticWebAssets);
            async Task DoTarget(LockFileTarget target)
            {
                foreach (var lib in target.Libraries)
                {
                    if (lib.Type == "package")
                    {
                        if (lib.Name != null)
                        {
                            await AddReference(project, lib.Name, lib.Version?.ToString(), refs, symbols, staticWebAssets);
                            if (lib.Dependencies != null)
                            {
                                foreach (var ilib in lib.Dependencies)
                                {
                                    await AddReference(project, ilib.Id, ilib.VersionRange.MaxVersion?.ToString(), refs, symbols, staticWebAssets);
                                }
                            }
                            if (lib.RuntimeAssemblies != null)
                            {
                                foreach (var ilib in lib.RuntimeAssemblies)
                                {
                                    var name = Path.GetFileNameWithoutExtension(ilib.Path);
                                    await AddReference(project, name, null, refs, symbols, staticWebAssets);
                                }
                            }
                            if (lib.CompileTimeAssemblies != null)
                            {
                                foreach (var ilib in lib.CompileTimeAssemblies)
                                {
                                    var name = Path.GetFileNameWithoutExtension(ilib.Path);
                                    await AddReference(project, name, null, refs, symbols, staticWebAssets);
                                }
                            }
                        }
                    }
                }
            }
            if (target != null)
            {
                await DoTarget(target);
            }
            else if (projectAssetJson.Targets != null)
            {
                foreach (var mtarget in projectAssetJson.Targets)
                {
                    await DoTarget(mtarget);
                }
            }
            foreach (var frm in projectAssetJson.PackageSpec.TargetFrameworks)
            {
                foreach (var fref in frm.FrameworkReferences)
                {
                    var name = fref.Name;
                    var packBaseFolder = $"{dotnetFolder}{Path.DirectorySeparatorChar}packs{Path.DirectorySeparatorChar}{name}.Ref";
                    if (Directory.Exists(packBaseFolder))
                    {
                        var targetFramework = project.GetBaseTargetFramework();
                        string versionPrefix = targetFramework.Replace("net", "");
                        var latestVersionFolder = Directory.GetDirectories(packBaseFolder, $"{versionPrefix}.*")
                            .Select(Path.GetFileName)
                            .OrderByDescending(v => v)
                            .FirstOrDefault();
                        if (latestVersionFolder == null)
                        {
                            targetFramework = defaultTargetFramework;
                            latestVersionFolder = Directory.GetDirectories(packBaseFolder, $"{defaultTargetFramework.Replace("net", "")}.*")
                                .Select(Path.GetFileName)
                                .OrderByDescending(v => v)
                                .FirstOrDefault();
                        }
                        if (latestVersionFolder != null)
                        {
                            var packFolder = $"{packBaseFolder}{Path.DirectorySeparatorChar}{latestVersionFolder}{Path.DirectorySeparatorChar}ref{Path.DirectorySeparatorChar}{targetFramework}";
                            if (Directory.Exists(packFolder))
                            {
                                //bool IsTypeForwarding(string path)
                                //{
                                //    Assembly asm = Assembly.ReflectionOnlyLoadFrom(path);
                                //    // Retrieve all exported forwarded types
                                //    Type[] forwardedTypes = asm.GetForwardedTypes();

                                //    Console.WriteLine($"Assembly: {asm.FullName}");
                                //    Console.WriteLine($"Total Type Forwards: {forwardedTypes.Length}");

                                //    foreach (var type in forwardedTypes)
                                //    {
                                //        Console.WriteLine($"Forwarded Type: {type.FullName} -> Destination: {type.Assembly.FullName}");
                                //    }
                                //}
                                var implicitReferences = Directory.GetFiles(packFolder, "*.dll");
                                foreach (var reff in implicitReferences)
                                {
                                    var refName = Path.GetFileNameWithoutExtension(reff);
                                    await AddReference(project, refName, null, refs, symbols, staticWebAssets);
                                }
                            }
                            else
                            {
                                Console.WriteLine($"No targeting pack at \"{packFolder}\"!");
                            }
                        }
                        else
                        {
                            Console.WriteLine($"No framework version \"{versionPrefix}\" in \"{packBaseFolder}\"!");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"Framework reference folder not at \"{packBaseFolder}\"!");
                    }
                }
            }
        }

        public static MetadataReference? GetMetadataReference(IProject project, /*out string binPath,*/ out string binPathJs)
        {
            var libName = project.GetAssemblyName();
            binPathJs = Path.Combine(project.GetOutputPath(), libName + ".js.dll");
            //binPath = Path.Combine(project.GetOutputPath(), libName + ".dll");
            if (/*!File.Exists(binPath) && */!File.Exists(binPathJs))
                return null;
            return MetadataReference.CreateFromFile(/*File.Exists(binPathJs) ? */binPathJs /*: binPath*/);
        }

        IList<LockFileTargetLibrary> Sort(IList<LockFileTargetLibrary> libraries)
        {
            var libraryMap = libraries.ToDictionary(l => l.Name!, l => l, StringComparer.OrdinalIgnoreCase);
            var sortedLibraries = new List<LockFileTargetLibrary>();
            var visited = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // false = visiting, true = visited

            // 2. Local function for Depth-First Search (DFS) topological sort
            void Visit(LockFileTargetLibrary library)
            {
                if (visited.TryGetValue(library.Name!, out bool isFullyVisited))
                {
                    if (!isFullyVisited)
                    {
                        // Optional: Circular dependency detected (a -> b -> a). 
                        // We break out to prevent infinite loops.
                        return;
                    }
                    return; // Already processed
                }

                // Mark as currently visiting
                visited[library.Name] = false;

                // Process all dependencies first (bottom of the chain)
                foreach (var dependency in library.Dependencies)
                {
                    if (libraryMap.TryGetValue(dependency.Id, out var dependentLibrary))
                    {
                        Visit(dependentLibrary);
                    }
                }

                // Mark as fully processed
                visited[library.Name] = true;

                // Add to the final list
                sortedLibraries.Add(library);
            }

            // 3. Execute the sort for all libraries in the target
            foreach (var library in libraries)
            {
                Visit(library);
            }
            return sortedLibraries;
        }

        HttpClient http = new HttpClient();
        Task<(MetadataReference[], string[], string[])> GetReferencesForProject(IProject project)
        {
            return "Loading References".ProfileAsync(async () =>
            {
                List<MetadataReference> refs = new List<MetadataReference>();
                List<string?> symbols = new();
                List<string?> staticWebAssets = new();

                var settings = NuGet.Configuration.Settings.LoadDefaultSettings(null);
                var nugetPackageFolder = NuGet.Configuration.SettingsUtility.GetGlobalPackagesFolder(settings);

                var lockFile = GetLockFile(project, out var content);

                var disableImplicit = project.Evaluate("DisableImplicitFrameworkReferences").LastOrDefault();
                bool enableImplicitImport = string.IsNullOrEmpty(disableImplicit);
                if (disableImplicit?.Equals("true", StringComparison.InvariantCultureIgnoreCase) ?? false)
                {
                    enableImplicitImport = false;
                }
                var tfm = project.GetBaseTargetFramework();
                var otfm = tfm;
                if (tfm.EndsWith("-browser"))
                    tfm = tfm.Substring(0, tfm.Length - 8);
                var target = lockFile.Targets.Count == 1 ? lockFile.Targets.Single() :
                    (lockFile.Targets.SingleOrDefault(l => l.Name.Contains("-browser")) ??
                    lockFile.Targets.SingleOrDefault(f => f.Name == otfm) ??
                    lockFile.Targets.SingleOrDefault(f => f.Name == tfm) ??
                    lockFile.Targets.SingleOrDefault(f => f.Name == "netstandard2.0") ??
                    lockFile.Targets.SingleOrDefault(l => l.Name.Contains("browser")))!;
                if (enableImplicitImport)
                {
                    await ImportPackagesToCache(project, lockFile, target, refs, symbols!, staticWebAssets!);
                }
                var sortLibraries = Sort(target.Libraries);
                foreach (var lib in sortLibraries)
                {
                    var llib = lockFile.Libraries.First(e => e.Name == lib.Name);
                    if (lib.Type == "package")
                    {
                        await AddReference(project, lib.Name!, lib.Version?.ToString(), refs, symbols!, staticWebAssets!);
                    }
                    else if (lib.Type == "project")
                    {
                        var libName = Path.GetFileName(lib.Name)!;
                        if (!libName.StartsWith($"{Constants.ProjectName}."))
                            libName = Constants.ProjectName + "." + libName;
                        var depProject = await project.LoadDependency(null, libName);
                        if (depProject == null)
                            continue;
                        var pref = GetMetadataReference(depProject,/* out string binPath,*/ out string binPathJs) ??
                            throw new InvalidOperationException($"Expected dll file not found at {binPathJs}. Ensure that project has built successfully.");
                        var dllName = Path.GetFileName(pref.Display);
                        var symbolFile = Path.Combine(depProject.GetOutputPath(), libName + ".Symbols.yaml");
                        var staticWebAsset = Path.Combine(depProject.DirectoryPath, "wwwroot");
                        var existingIndex = refs.FindIndex(e => Path.GetFileName(e.Display) == dllName);
                        if (existingIndex >= 0) //override package reference with project reference, if clashes occur
                        {
                            refs[existingIndex] = pref;
                            symbols[existingIndex] = symbolFile;
                            staticWebAssets[existingIndex] = staticWebAsset;
                            continue;
                        }
                        else
                        {
                            refs.Add(pref);
                        }
                        if (File.Exists(symbolFile))
                        {
                            symbols.Add(symbolFile);
                        }
                        else
                        {
                            symbols.Add(null);
                        }
                        if (Directory.Exists(staticWebAsset))
                        {
                            staticWebAssets.Add(staticWebAsset);
                        }
                        else
                        {
                            staticWebAssets.Add(null);
                        }
                    }
                }

                return (refs.ToArray(), symbols.Where(t => t != null).Select(t => t!).ToArray(), staticWebAssets.Where(t => t != null).Select(t => t!).ToArray());
            });
        }

        public IEnumerable<SyntaxTree> GetSyntaxTrees(IProject project, string[] sourceCodePath, string[]? sourceCodes, IEnumerable<string>? globalUsings)
        {
            //project.GetName();
            List<SyntaxTree> syntaxTrees = new List<SyntaxTree>();

            var constants = project.Evaluate("DefineConstants").LastOrDefault()?.Split([';'], StringSplitOptions.RemoveEmptyEntries);
            var options = CSharpParseOptions.Default
                //.WithLanguageVersion(LanguageVersion.Latest)
                .WithLanguageVersion(LanguageVersion.Preview)
                .WithPreprocessorSymbols((constants ?? Enumerable.Empty<string>()).Concat([
                "NETJS",
                "NET",
                "NETCOREAPP",
                "NET11_0_OR_GREATER",
                "NET10_0_OR_GREATER",
                "NET9_0_OR_GREATER",
                "NET8_0_OR_GREATER",
                "NET7_0_OR_GREATER",
                "NET6_0_OR_GREATER",
                "NET5_0_OR_GREATER",
                "NET4_0_OR_GREATER",
                "NET3_0_OR_GREATER",
                "NETCOREAPP3_0_OR_GREATER"]));


            if (globalUsings != null)
            {
                var globalUsingNodes = globalUsings.Select(ns => SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(ns))
                 .WithGlobalKeyword(SyntaxFactory.Token(SyntaxKind.GlobalKeyword)
                     .WithTrailingTrivia(SyntaxFactory.Space))
                 .WithUsingKeyword(SyntaxFactory.Token(SyntaxKind.UsingKeyword)
                     .WithTrailingTrivia(SyntaxFactory.Space))
                 .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)
                     .WithTrailingTrivia(SyntaxFactory.CarriageReturnLineFeed))
                ).ToArray();

                var compilationUnit = SyntaxFactory.CompilationUnit().WithUsings(SyntaxFactory.List(globalUsingNodes));
                var globalUsingsTree = CSharpSyntaxTree.Create(compilationUnit, options).WithFilePath("GlobalUsings.cs");
                syntaxTrees.Add(globalUsingsTree);
            }

            sourceCodePath.Select((s, i) => (s, i))
                .AsParallel()
                //.WithDegreeOfParallelism(4)
                .ForAll((path) =>
            {
                var parsedSyntaxTree = SyntaxFactory.ParseSyntaxTree(sourceCodes != null ? sourceCodes[path.i] : File.ReadAllText(path.s), options, path: path.s, encoding: Encoding.UTF8);
                lock (syntaxTrees)
                    syntaxTrees.Add(parsedSyntaxTree);
            });
            //int index = 0;
            //foreach (var path in sourceCodePath)
            //{
            //    //var codeString =/* SourceText.From*/(sourceCode);
            //    var parsedSyntaxTree = SyntaxFactory.ParseSyntaxTree(sourceCodes != null ? sourceCodes[index] : File.ReadAllText(path), options, path: path, encoding: Encoding.UTF8);
            //    syntaxTrees.Add(parsedSyntaxTree);
            //    index++;
            //}
            return syntaxTrees;
        }
        (MetadataReference[], string[], string[])? referenceAndSymbols;
        public async Task<CSharpCompilation> CreateCompilation(IProject project,
            string[] sourceCodePath,
            string[]? sourceCodes,
            IEnumerable<string>? globalUsings,
            List<MetadataReference>? references,
            List<string>? symbols,
            List<string>? staticWebAssets)
        {
            var syntaxTrees = GetSyntaxTrees(project, sourceCodePath, sourceCodes, globalUsings);
            referenceAndSymbols ??= await GetReferencesForProject(project);
            references?.AddRange(referenceAndSymbols.Value.Item1);
            symbols?.AddRange(referenceAndSymbols.Value.Item2);
            staticWebAssets?.AddRange(referenceAndSymbols.Value.Item3);
            var options = (project.CompilationOptions as CSharpCompilationOptions)?.WithAllowUnsafe(true) ?? new CSharpCompilationOptions(
                    OutputKind.DynamicallyLinkedLibrary,
                    optimizationLevel: OptimizationLevel.Debug,
                    assemblyIdentityComparer: DesktopAssemblyIdentityComparer.Default,
                    allowUnsafe: true);

            //Make sure we expose private and internal members from metadata, especially for name overload resolution
            var importOptionsProperty = typeof(CSharpCompilationOptions)
                .GetProperty("MetadataImportOptions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

            if (importOptionsProperty != null)
            {
                // The internal MetadataImportOptions enum maps exactly to these byte values:
                // Public = 0, Internal = 1, All = 2
                byte importAllMembers = 2;
                importOptionsProperty.SetValue(options, importAllMembers);
            }

            //var prop = typeof(CSharpCompilationOptions)
            //    .GetProperty("TopLevelBinderFlags", BindingFlags.Instance | BindingFlags.NonPublic);
            //if (prop != null)
            //{
            //    // 0x00400000 (or 1 << 22) represents BinderFlags.IgnoreAccessibility inside Roslyn
            //    uint ignoreAccessibilityFlag = 0x00400000;
            //    prop.SetValue(options, ignoreAccessibilityFlag);
            //}
            //var name = project.GetName();
            //if (name != options.ModuleName)
            //    options = options.WithModuleName(name);
            return CSharpCompilation.Create(project.GetAssemblyName(),
                syntaxTrees.ToArray(),
                references: references?.ToArray() ?? referenceAndSymbols.Value.Item1,
                options: options);
        }
    }
}