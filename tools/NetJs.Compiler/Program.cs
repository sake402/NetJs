using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;
using NetJs.Compiler;
using NetJs.Translator;
using NetJs.Translator.CSharpToJavascript;
using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using CodeAnalysisProject = Microsoft.CodeAnalysis.Project;
using MsBuildProject = Microsoft.Build.Evaluation.Project;

// Force the C# workspace assembly to load so MEF registers CSharpCompilationFactory
_ = typeof(Microsoft.CodeAnalysis.CSharp.Formatting.CSharpFormattingOptions);
MSBuildLocator.RegisterDefaults();

TextWriter originalConsole = Console.Out;
TextWriter defaultLogWriter = new StringWriter();
var consoleWriter = new DuplicityWriter(originalConsole, defaultLogWriter);
using var duplicityWriter = TextWriter.Synchronized(consoleWriter);
Console.SetOut(duplicityWriter);


string dotnetPath = (await $"{(OperatingSystem.IsWindows() ? "where" : "which")} dotnet".CLI()).StdOut.Trim();
string dotnetVersion = (await "dotnet --version".CLI()).StdOut.Trim();
var dotnetSDKs = (await "dotnet --list-sdks".CLI()).StdOut.Trim();
var sdks = dotnetSDKs.Split('\r').Select(e => e.Trim());
var sdk = sdks.Last();
var match = Regex.Match(sdk, @"^([^\s]+)\s+\[([^\]]+)\]");
if (!match.Success)
    throw new InvalidOperationException("Expected format of dotnet --list-sdks is \"{version} [{path}]\"");
var sdkVersion = match.Groups[1].Value;
var sdkPath = match.Groups[2].Value; ;
var dotnetFolder = Path.GetDirectoryName(dotnetPath) + "\\";
var directory = Directory.GetCurrentDirectory();
var sdkMajor = string.Join(".", sdkVersion.Split('.').Take(2));
var defaultTargetFramework = "net" + sdkMajor;

string dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetJs");
if (!Directory.Exists(dataFolder))
    Directory.CreateDirectory(dataFolder);
var tempFolder = Path.Combine(Path.GetTempPath(), "NetJs");

var serializer = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
var deSerializer = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).IgnoreUnmatchedProperties().Build();

var config = new Config();
var configFile = Path.Combine(dataFolder, "config.yaml");
if (File.Exists(configFile))
{
    var yaml = File.ReadAllText(configFile);
    config = deSerializer.Deserialize<Config>(yaml);
}

Console.WriteLine();
Console.WriteLine($"Using dotnet {dotnetVersion} @ {dotnetPath}. SDK {sdkVersion} @ {sdkPath}");
Console.WriteLine($"Using Input Package: \"{config.InputPackageSource}\"");
Console.WriteLine($"Using Output Package: \"{config.OutputPackageSink}\"");
Console.WriteLine($"Using Temp Folder: \"{tempFolder}\"");
Console.WriteLine($"Using Data Folder: \"{dataFolder}\"");
Console.WriteLine();

var rootCommand = new RootCommand("NetJs");


var doctorCommand = new Command("doctor", "Creates csproj files from dotnet runtime and aspnetcore from official dotnet repo");
doctorCommand.Aliases.Add("--doctor");
var fileArgument = new Argument<FileInfo>("file") { Description = "Path to the doctor.libraries.xml file" };
doctorCommand.Add(fileArgument);
doctorCommand.SetAction(Doctor);


var watchCommand = new Command("watch", "Watch directory for file changes and build accordingly");
watchCommand.Aliases.Add("--watch");
watchCommand.SetAction(Watch);


var buildCommand = new Command("build", "Build a project");
var nugetPackCommand = new Command("pack", "Pack a project to nuget.org");
buildCommand.Aliases.Add("--build");
var projectOption = new Option<FileInfo>("--project") { Description = "Path to the project to build" };
//projectOption.Aliases.Add("-p");
var configOption = new Option<string>("--configuration") { Description = "Build configuration. Debug/Release" };
configOption.Aliases.Add("-c");
var singleBuildOption = new Option<bool>("--single") { Description = "Build only this project" };
singleBuildOption.Aliases.Add("-s");
var forceBuildOption = new Option<bool>("--force") { Description = "Build this project even if up to date" };
forceBuildOption.Aliases.Add("-f");
var noEmitBuildOption = new Option<bool>("--noemit") { Description = "D not emit another dll from cs code rewritten" };
noEmitBuildOption.Aliases.Add("-ne");
var propertiesOption = new Option<Dictionary<string, string>>("--property") { Description = "Build properties", Arity = ArgumentArity.ZeroOrMore };
propertiesOption.Aliases.Add("-p");
propertiesOption.CustomParser = (result) =>
{
    var dictionary = new Dictionary<string, string>();
    foreach (var token in result.Tokens)
    {
        var parts = token.Value.Split('=', 2);
        if (parts.Length == 2)
        {
            // Overwrites if the same key is passed multiple times
            dictionary[parts[0]] = parts[1];
        }
        else
        {
            result.AddError($"Invalid format for property: '{token.Value}'. Use Key=Value.");
            return null!;
        }
    }
    return dictionary;
};
buildCommand.Options.Add(projectOption);
buildCommand.Options.Add(configOption);
buildCommand.Options.Add(singleBuildOption);
buildCommand.Options.Add(forceBuildOption);
buildCommand.Options.Add(noEmitBuildOption);
buildCommand.Options.Add(propertiesOption);
buildCommand.SetAction(Build);

nugetPackCommand.Options.Add(projectOption);
nugetPackCommand.Options.Add(configOption);
nugetPackCommand.Options.Add(singleBuildOption);
nugetPackCommand.Options.Add(propertiesOption);
nugetPackCommand.SetAction(NugetPack);

var cacheCommand = new Command("cache", "Manage package cache");

var cleanCommand = new Command("clean", "Clean the package cache folder in temp folder");
cleanCommand.SetAction(CleanPackageCache);

var pullCacheCommand = new Command("pull", "Pull the project package cache from github to this PC");
pullCacheCommand.Options.Add(projectOption);
pullCacheCommand.SetAction(PullPackageCache);

cacheCommand.Add(cleanCommand);
cacheCommand.Add(pullCacheCommand);

var configCommand = new Command("config", "Manage NetJs configuration");
var nameConfigOption = new Option<string>("--name") { Description = "Configuration name", Required = true };
nameConfigOption.Aliases.Add("-n");
var valueConfigOption = new Option<string>("--value") { Description = "Configuration value", Required = true };
valueConfigOption.Aliases.Add("-v");

var getConfigCommand = new Command("get", "Get a configuration");
configCommand.Add(getConfigCommand);
getConfigCommand.SetAction(GetConfig);

var setConfigCommand = new Command("set", "Set a configuration");
setConfigCommand.SetAction(SetConfig);
configCommand.Add(setConfigCommand);

getConfigCommand.Options.Add(nameConfigOption);
setConfigCommand.Options.Add(nameConfigOption);
setConfigCommand.Options.Add(valueConfigOption);

var serveCommand = new Command("serve", "Serve a project");
var serveDirectoryOption = new Option<string>("--folder") { Description = "Folder path to serve from" };
serveDirectoryOption.Aliases.Add("-f");
var servePortOption = new Option<int>("--port") { Description = "Port to use" };
servePortOption.Aliases.Add("-p");
serveCommand.Options.Add(servePortOption);
var serveOpenBrowserOption = new Option<bool>("--open") { Description = "Open Browser" };
serveOpenBrowserOption.Aliases.Add("-o");
serveCommand.Options.Add(serveOpenBrowserOption);

serveCommand.SetAction(Serve);

var pathToRootCommand = new Command("findRoot", "Run a static analysis and print call stack leading to a symbol");
pathToRootCommand.Options.Add(projectOption);
pathToRootCommand.Options.Add(propertiesOption);
var handleOption = new Option<ulong>("--handle") { Description = "Handle to symbol to find" };
//handleOption.Aliases.Add("-h");
pathToRootCommand.Options.Add(handleOption);
pathToRootCommand.SetAction(PrintPathToRoot);

var trimCommand = new Command("trim", "Trim an application based on trace data collected in the browser");
trimCommand.Options.Add(projectOption);
trimCommand.Options.Add(propertiesOption);
trimCommand.SetAction(ProfiledTrimming);

rootCommand.Subcommands.Add(doctorCommand);
rootCommand.Subcommands.Add(watchCommand);
rootCommand.Subcommands.Add(buildCommand);
rootCommand.Subcommands.Add(nugetPackCommand);
rootCommand.Subcommands.Add(cacheCommand);
rootCommand.Subcommands.Add(configCommand);
rootCommand.Subcommands.Add(serveCommand);
rootCommand.Subcommands.Add(pathToRootCommand);
rootCommand.Subcommands.Add(trimCommand);

return await rootCommand.Parse(args).InvokeAsync();

Dictionary<string, string> GetBuildProperties()
{
    var globalProperties = new Dictionary<string, string>();
    //globalProperties.Add("Configuration", "Debug");
    //if (addWasmPlatform)
    //globalProperties.Add("Platform", "wasm");
    return globalProperties;
}

async Task Doctor(ParseResult parseResult)
{
    FileInfo targetedFile = parseResult.GetValue(fileArgument)!;
    if (targetedFile.Exists)
    {
        string netJsPath = "E:\\Apps\\NetJs";
        SystemPrivateCoreLibProject.Generate(netJsPath);
        var doctorFile = File.ReadAllText(args[1]);
        var doc = XElement.Parse(doctorFile); // validate XML
        var projects = doc.Elements("Project");
        var doctor = new LibraryDoctor(netJsPath);
        List<string> projectFiles = new();
        var allProjects = projects.Select(p => p.Attribute("Include")!.Value.Replace("$(DotnetGitRoot)", doctor.DotnetGitRoot));

        int index = 0;
        foreach (var project in projects)
        {
            var projectFile = await doctor.Doctor(netJsPath, project, allProjects, index);
            projectFiles.Add(projectFile);
            index++;
        }
        var netJsAll = $@"
<Project Sdk=""Microsoft.NET.Sdk.Razor"">
  <PropertyGroup>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
  </PropertyGroup>
  <ItemGroup>
{string.Join("\r\n", projectFiles.Except(["$(NewLibrariesProjectRoot)System.Private.CoreLib.Generators\\NetJs.System.Private.CoreLib.Generators.csproj"]).Select(e => $"    <ProjectReference Include=\"{e}\" />"))}
  </ItemGroup>
</Project>
";
        File.WriteAllText($"{netJsPath}\\libraries\\NetJs.All\\NetJs.All.csproj", netJsAll);
    }
    else
    {
        Console.WriteLine("File not found");
    }
}

async Task Watch(ParseResult parseResult)
{
    var workspace = MSBuildWorkspace.Create();
    var buildProperties = GetBuildProperties();
    var projectCollection = new Microsoft.Build.Evaluation.ProjectCollection();
    await Watch(directory);

    async Task Watch(string directory)
    {
        Dictionary<string, ProjectContext> contexts = new Dictionary<string, ProjectContext>();

        async Task<IEnumerable<(CodeAnalysisProject CodeAnalysis, MsBuildProject MsBuild)>> DiscoverProjects()
        {
            Console.WriteLine($"Scanning for projects in \"{directory}\"...");
            var projects = Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories);
            List<(CodeAnalysisProject, MsBuildProject)> list = new();
            foreach (var path in projects)
            {
#if DEBUG
                //Resolves "Updating 'attribute' requires restarting the application caused by AssemblyInformationalVersionAttribute" in development environment
                if (path.Contains("\\dotnet\\") || path.Contains("\\3rdparty\\") || path.Contains("\\tools\\") || path.Contains("\\_Deprecated\\"))
                    continue;
#endif
                Console.WriteLine($"Enumerating project \"{path}\"...");
                try
                {
                    var codeAnalysisProject = workspace.CurrentSolution.Projects.FirstOrDefault(f => f.FilePath == path) ?? await workspace.OpenProjectAsync(path);
                    var msProject = new MsBuildProject(path, buildProperties, null, projectCollection);
                    list.Add((codeAnalysisProject, msProject));
                }
                catch (Exception e) { Console.WriteLine(e.Message); }
            }
            return list;
        }

        var projects = await DiscoverProjects();

        Console.WriteLine($"\r\n{projects.Count()} projects found in {directory}!");

        foreach (var _project in projects)
        {
            var project = _project;
            FileSystemWatcher razorWatcher = new FileSystemWatcher(Path.GetDirectoryName(project.MsBuild.FullPath)!);
            razorWatcher.NotifyFilter =
                 NotifyFilters.Attributes
                 | NotifyFilters.CreationTime
                 | NotifyFilters.DirectoryName
                 | NotifyFilters.FileName
                 | NotifyFilters.LastAccess
                 | NotifyFilters.LastWrite
                | NotifyFilters.Security
                | NotifyFilters.Size
                ;
            razorWatcher.Filter = "*.razor";
            razorWatcher.IncludeSubdirectories = true;
            razorWatcher.EnableRaisingEvents = true;
            razorWatcher.Changed += (s, e) =>
            {
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"razorWatcher.Changed: {e.FullPath}, {e.ChangeType}");
            };
            razorWatcher.Created += (s, e) =>
            {
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"razorWatcher.Created: {e.FullPath}, {e.ChangeType}");
            };
            razorWatcher.Renamed += (s, e) =>
            {
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"razorWatcher.Renamed: {e.FullPath}, {e.ChangeType}");
            };

            FileSystemWatcher csWatcher = new FileSystemWatcher(Path.GetDirectoryName(project.MsBuild.FullPath)!);
            csWatcher.NotifyFilter =
                 NotifyFilters.Attributes
                 | NotifyFilters.CreationTime
                 | NotifyFilters.DirectoryName
                 | NotifyFilters.FileName
                 | NotifyFilters.LastAccess
                 | NotifyFilters.LastWrite
                | NotifyFilters.Security
                | NotifyFilters.Size
                ;
            csWatcher.Filter = "*.cs";
            csWatcher.IncludeSubdirectories = true;
            csWatcher.EnableRaisingEvents = true;
            csWatcher.Changed += (s, e) =>
            {
                if (e.FullPath.EndsWith(".g.cs"))
                    return;
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"csWatcher.Changed: {e.FullPath}, {e.ChangeType}");
            };
            csWatcher.Created += (s, e) =>
            {
                if (e.FullPath.EndsWith(".g.cs"))
                    return;
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"csWatcher.Created: {e.FullPath}, {e.ChangeType}");
            };
            csWatcher.Renamed += (s, e) =>
            {
                if (e.FullPath.EndsWith(".g.cs"))
                    return;
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"csWatcher.Renamed: {e.FullPath}, {e.ChangeType}");
            };

            FileSystemWatcher csProjWatcher = new FileSystemWatcher(Path.GetDirectoryName(project.MsBuild.FullPath)!);
            csProjWatcher.NotifyFilter =
                 NotifyFilters.Attributes
                 | NotifyFilters.CreationTime
                 | NotifyFilters.DirectoryName
                 | NotifyFilters.FileName
                 | NotifyFilters.LastAccess
                 | NotifyFilters.LastWrite
                | NotifyFilters.Security
                | NotifyFilters.Size
                ;
            csProjWatcher.Filter = "*.csproj";
            csProjWatcher.IncludeSubdirectories = true;
            csProjWatcher.EnableRaisingEvents = true;
            csProjWatcher.Changed += (s, e) =>
            {
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"csProjWatcher.Changed: {e.FullPath}, {e.ChangeType}");
            };
            csProjWatcher.Created += (s, e) =>
            {
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"csProjWatcher.Created: {e.FullPath}, {e.ChangeType}");
            };
            csProjWatcher.Renamed += (s, e) =>
            {
                TryProcessProject(project.CodeAnalysis, project.MsBuild, $"csProjWatcher.Renamed: {e.FullPath}, {e.ChangeType}");
            };


            contexts[project.MsBuild.FullPath] = new ProjectContext(razorWatcher, csWatcher);
        }

        Console.WriteLine("\r\nWaiting for changes...");
        Thread.Sleep(Timeout.InfiniteTimeSpan);

        async void TryProcessProject(CodeAnalysisProject caProject, MsBuildProject msProject, string? why)
        {
            if (why != null)
                Console.WriteLine(why);
            //lock (msProject)
            {
                var context = contexts[msProject.FullPath];
                await context.Lock.WaitAsync();
                try
                {
                    if (context.LastProcessed == DateTime.MinValue || DateTime.Now - context.LastProcessed > TimeSpan.FromSeconds(5))
                    {
                        await $"Building \"{msProject.FullPath}\"...".ProfileAsync(async () =>
                        {
                            try
                            {
                                var wProject = new ProjectWrapper(workspace, projectCollection, caProject, msProject, buildProperties);
                                var translator = new Translator(config, dotnetPath, dotnetVersion, sdkPath, sdkVersion, defaultTargetFramework, dataFolder, tempFolder, wProject, new ProjectBinOutputProvider(wProject));
                                await translator.Build();
                            }
                            catch (Exception e)
                            {
                                while (e != null)
                                {
                                    Console.WriteLine(e.GetType().FullName);
                                    Console.WriteLine(e.Message);
                                    Console.WriteLine(e.StackTrace);
                                    e = e.InnerException!;
                                }
                            }
                        });
                        Console.WriteLine("\r\nWaiting for changes...");
                        context.LastProcessed = DateTime.Now;
                    }
                }
                finally
                {
                    context.Lock.Release();
                }
            }
        }
    }
}

string? GetCsProjFile(ParseResult parseResult)
{
    string? csProjectFile = null;
    var projectFileInfo = parseResult.GetValue(projectOption);
    if (projectFileInfo != null)
    {
        csProjectFile = projectFileInfo.FullName;
    }
    else
    {
        var projects = Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories);
        var project = (projects.Count() == 1 ? projects.FirstOrDefault() :
        projects.Count() > 1 ? throw new InvalidOperationException($"Multiple project file found in directory {directory}. Specify the one to build using --project") :
        throw new InvalidOperationException($"No project file found in directory {directory}"));
        csProjectFile = project;
    }
    return csProjectFile;
}

async Task ForEachProject(ParseResult parseResult, Func<ForEachProjectBuildContext, Task> each, string? fallbackConfiguration = null)
{
    //ForEachProjectBuildContext context = new ForEachProjectBuildContext();
    var cProjectFile = GetCsProjFile(parseResult)!;
    //var projectFileInfo = parseResult.GetValue(projectOption);
    var singleBuild = parseResult.GetValue(singleBuildOption);
    var buildProperties = parseResult.GetValue(propertiesOption) ?? new Dictionary<string, string>();
    var configuration = parseResult.GetValue(configOption) ?? fallbackConfiguration;
    if (configuration != null)
        buildProperties["Configuration"] = configuration;
    if (!buildProperties.ContainsKey("TargetFramework"))
    {
        var projInfo = CsProjectInfo.GetProjectDefinition(cProjectFile);
        if (projInfo?.TargetFramework == null && projInfo?.TargetFrameworks != null)
        {
            var tfm = buildProperties["TargetFramework"] = ProjectWrapper.OrderTfmsOldestToNewest(projInfo.TargetFrameworks.Split(';')).Last();
            Console.WriteLine($"Using TFM {tfm}!");
        }
        else if (projInfo?.TargetFramework == null)
        {
            var tfm = buildProperties["TargetFramework"] = defaultTargetFramework;// + "-browser";
            Console.WriteLine($"Using TFM {tfm}!");
        }
    }
    var noEmit = parseResult.GetValue(noEmitBuildOption);
    //var csProjectFile = projectFile;
    var workspace = MSBuildWorkspace.Create(buildProperties);
    var projectCollection = new Microsoft.Build.Evaluation.ProjectCollection();
    Dictionary<string, TaskCompletionSource<Exception?>> processing = new();
    SemaphoreSlim slock = new(1);
    SemaphoreSlim maxParallelBuild = new(4);
    await "Opening workspace".ProfileAsync(async () =>
    {
        workspace.RegisterWorkspaceFailedHandler(e =>
        {
            Console.WriteLine(e.Diagnostic.Message);
        });
        await workspace.OpenProjectAsync(cProjectFile);
    });
    await "Building".ProfileAsync(async () =>
    {
        var exception = await DoWithDependencies(cProjectFile, buildProperties);
        if (exception != null)
            throw exception;
    });
    async Task<Exception?> DoWithDependencies(string csProjectFile, Dictionary<string, string> buildProperties)
    {
        var projectFolder = Path.GetDirectoryName(csProjectFile)!;
        await slock.WaitAsync().ConfigureAwait(false);
        if (processing.TryGetValue(csProjectFile, out var tcs))
        {
            slock.Release();
            return await tcs.Task.ConfigureAwait(false);
        }
        tcs = new TaskCompletionSource<Exception?>();
        processing.Add(csProjectFile, tcs);
        slock.Release();
        var codeAnalysisProject = workspace.CurrentSolution.Projects.First(f => f.FilePath?.Equals(csProjectFile, StringComparison.InvariantCultureIgnoreCase) ?? false);
        Exception? result = null;
        do
        {
            var logDestination = defaultLogWriter;
            if (!singleBuild)
            {
                logDestination = new StringWriter();
                consoleWriter.AsyncLocalWriter.Value = logDestination;
            }
            var msBuildProject = projectCollection.LoadedProjects.SingleOrDefault(s => s.FullPath == csProjectFile) ?? new MsBuildProject(csProjectFile, buildProperties, null, projectCollection);
            //bool dependencyBuilt = false;
            if (!singleBuild)
            {
                var csProjectDependencies = msBuildProject.Items.Where(i => i.ItemType == "ProjectReference" && !i.GetMetadataValue("OutputItemType").Equals("Analyzer", StringComparison.InvariantCultureIgnoreCase) && !i.GetMetadataValue("ReferenceOutputAssembly").Equals("false", StringComparison.InvariantCultureIgnoreCase)).Select(e => e.EvaluatedInclude);
                var tasks = new List<Task<Exception?>>();
                foreach (var _csProj in csProjectDependencies)
                {
                    var csProj = _csProj.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
                    if (!Path.IsPathRooted(csProj))
                        csProj = Path.GetFullPath(Path.Combine(projectFolder, csProj));
                    var buildP = buildProperties.Where(e => e.Key != "TargetFramework").ToDictionary(e => e.Key, e => e.Value);
                    var projInfo = CsProjectInfo.GetProjectDefinition(csProj);
                    if (projInfo?.TargetFramework == null && projInfo?.TargetFrameworks != null)
                    {
                        var tfm = buildP["TargetFramework"] = ProjectWrapper.OrderTfmsOldestToNewest(projInfo.TargetFrameworks.Split(';')).Last();
                    }
                    else if (projInfo?.TargetFramework == null)
                    {
                        buildP["TargetFramework"] = defaultTargetFramework;
                    }
                    var task = DoWithDependencies(csProj!, buildP);
                    tasks.Add(task);
                }
                try
                {
                    await Task.WhenAll(tasks).ConfigureAwait(false);
                }
                catch { }
                var taskExceptions = tasks.Where(e => e.Exception != null).SelectMany(e =>
                {
                    if (e.Exception is AggregateException age)
                        return age.InnerException != null ? [age.InnerException] : age.InnerExceptions;
                    return [e.Exception!];
                });
                var exceptions = tasks.Where(e => e.Result != null).SelectMany(e =>
                {
                    if (e.Result is AggregateException age)
                        return age.InnerException != null ? [age.InnerException] : age.InnerExceptions;
                    return [e.Result!];
                });
                if (taskExceptions.Any() || exceptions.Any())
                {
                    result = new AggregateException(taskExceptions.Concat(exceptions).ToArray());
                    break;
                }
            }
            var wProject = new ProjectWrapper(workspace, projectCollection, codeAnalysisProject, msBuildProject, buildProperties);
            var context = new ForEachProjectBuildContext
            {
                CsProjectFile = csProjectFile,
                MsBuildProject = msBuildProject,
                CodeAnalysisProject = codeAnalysisProject,
                Workspace = workspace,
                ProjectCollection = projectCollection,
                BuildProperties = buildProperties,
                ProjectFolder = projectFolder,
                LogDestination = logDestination,
                MaxParallelBuild = maxParallelBuild,
                Project = wProject
            };
            await each(context);
            result = context.Result;
        } while (false);
        tcs.SetResult(result);
        return result;
    }
}

async Task Build(ParseResult parseResult, CancellationToken cancellationToken)
{
    var forceBuild = parseResult.GetValue(forceBuildOption);
    var noEmit = parseResult.GetValue(noEmitBuildOption);
    await ForEachProject(parseResult, async context =>
    {
        //var wProject = new ProjectWrapper(context.Workspace, context.ProjectCollection, context.CodeAnalysisProject, context.MsBuildProject, context.BuildProperties);
        var sources = context.Project.GetSourceFiles();
        var objFolder = context.MsBuildProject.Evaluate("IntermediateOutputPath");
        var timeStampFile = $"{objFolder}{Path.DirectorySeparatorChar}NetJsBuild.timestamp";
        if (!Path.IsPathRooted(timeStampFile))
            timeStampFile = Path.Combine(context.ProjectFolder, timeStampFile);
        DateTime? lastBuildTime = null;
        if (File.Exists(timeStampFile))
        {
            lastBuildTime = new FileInfo(timeStampFile).LastWriteTime;
        }
        if (forceBuild /*|| dependencyBuilt*/ ||
            lastBuildTime == null ||
            sources.Any(s => new FileInfo(s).LastWriteTime > lastBuildTime) ||
            MetadataProvider.GetMetadataReference(context.Project, out _) == null)
        {
            Translator translator = default!;
            try
            {
                await context.MaxParallelBuild.WaitAsync().ConfigureAwait(false);
                Console.WriteLine($"");
                Console.WriteLine($"--------------------------------------------------");
                Console.WriteLine($"");
                Console.WriteLine($"Building \"{context.CsProjectFile}\"");
                translator = new Translator(config, dotnetPath, dotnetVersion, sdkPath, sdkVersion, defaultTargetFramework, dataFolder, tempFolder, context.Project, new ProjectBinOutputProvider(context.Project))
                {
                    DoEmitDll = !noEmit
                };
                //translator.LogTo = logWriter;
                await Task.Run(async () =>
                {
                    if (!await translator.Build())
                    {
                        throw new Exception($"Build Failed \"{context.CsProjectFile}\" {translator.Error}");
                    }
                }).ConfigureAwait(false);
                //if (!await translator.Build().ConfigureAwait(false))
                //{
                //    throw new Exception("Build Failed");
                //}
                Console.WriteLine();
                Console.WriteLine();
                Console.WriteLine($"BUILD \"{context.CsProjectFile}\" SUCCESS!");
                Console.WriteLine($"");
                Console.WriteLine($"--------------------------------------------------");
                Console.WriteLine($"");
                if (!File.Exists(timeStampFile))
                {
                    var dir = Path.GetDirectoryName(timeStampFile)!;
                    if (!Directory.Exists(dir))
                        Directory.CreateDirectory(dir);
                    var fs = File.Create(timeStampFile);
                    fs.Flush();
                    fs.Close();
                }
                var fi = new FileInfo(timeStampFile);
                fi.LastWriteTime = DateTime.Now;
            }
            catch (Exception e)
            {
                var ex = e;
                Console.WriteLine();
                Console.WriteLine();
                Console.WriteLine($"BUILD \"{context.CsProjectFile}\" ERROR!!!");
                while (e != null)
                {
                    Console.WriteLine(e.GetType().FullName);
                    Console.WriteLine(e.Message);
                    Console.WriteLine(e.StackTrace);
                    e = e.InnerException!;
                }
                Console.WriteLine($"");
                Console.WriteLine($"--------------------------------------------------");
                Console.WriteLine($"");
                context.Result = ex;
            }
            finally
            {
                context.MaxParallelBuild.Release();
                var projectTempFolder = Path.Combine(tempFolder, context.Project.GetName(), context.Project.GetTargetFramework());
                var logFile = Path.Combine(projectTempFolder, $"__build.log.txt");
                var directory = Path.GetDirectoryName(logFile);
                if (!Directory.Exists(directory))
                    Directory.CreateDirectory(directory!);
                File.WriteAllText(logFile, context.LogDestination.ToString() + "\r\n" + context.Result?.Message + "\r\n" + context.Result?.StackTrace);
            }
        }
        else
        {
            Console.WriteLine($"Build \"{context.CsProjectFile}\" up to date!");
            Console.WriteLine($"BUILD \"{context.CsProjectFile}\" SUCCESS!");
            Console.WriteLine($"");
            Console.WriteLine($"--------------------------------------------------");
            Console.WriteLine($"");
        }
    });
    //string? csProjectFile = GetCsProjFile(parseResult);
    ////var projectFileInfo = parseResult.GetValue(projectOption);
    //var singleBuild = parseResult.GetValue(singleBuildOption);
    //var forceBuild = parseResult.GetValue(forceBuildOption);
    //var buildProperties = parseResult.GetValue(propertiesOption) ?? new Dictionary<string, string>();
    //var configuration = parseResult.GetValue(configOption);
    //if (configuration != null)
    //    buildProperties["Configuration"] = configuration;
    //var noEmit = parseResult.GetValue(noEmitBuildOption);
    ////var csProjectFile = projectFile;
    //var workspace = MSBuildWorkspace.Create(buildProperties);
    //var projectCollection = new Microsoft.Build.Evaluation.ProjectCollection();
    //Dictionary<string, TaskCompletionSource<Exception?>> building = new();
    //SemaphoreSlim slock = new(1);
    //SemaphoreSlim maxParallelBuild = new(4);
    //Console.Write("Opening workspace...");
    //workspace.RegisterWorkspaceFailedHandler(e =>
    //{
    //    Console.WriteLine(e.Diagnostic.Message);
    //});
    //await workspace.OpenProjectAsync(csProjectFile!);
    //Console.WriteLine("Done!");
    //await "Building".ProfileAsync(async () =>
    //{
    //    var exception = await BuildWithDependencies(csProjectFile!, singleBuild, forceBuild);
    //    if (exception != null)
    //        throw exception;
    //});
    //async Task<Exception?> BuildWithDependencies(string csProjectFile, bool singleBuild, bool forceBuild)
    //{
    //    var projectFolder = Path.GetDirectoryName(csProjectFile)!;
    //    await slock.WaitAsync().ConfigureAwait(false);
    //    if (building.TryGetValue(csProjectFile, out var tcs))
    //    {
    //        slock.Release();
    //        return await tcs.Task.ConfigureAwait(false);
    //    }
    //    tcs = new TaskCompletionSource<Exception?>();
    //    building.Add(csProjectFile, tcs);
    //    //if (codeAnalysisProject == null)
    //    //{
    //    //    Console.WriteLine("");
    //    //    Console.Write("Opening workspace...");
    //    //    codeAnalysisProject = await workspace.OpenProjectAsync(csProjectFile!);
    //    //    Console.WriteLine("Done!");
    //    //}
    //    slock.Release();
    //    var codeAnalysisProject = workspace.CurrentSolution.Projects.First(f => f.FilePath?.Equals(csProjectFile, StringComparison.InvariantCultureIgnoreCase) ?? false);
    //    Exception? result = null;
    //    do
    //    {
    //        var logDestination = defaultLogWriter;
    //        if (!singleBuild)
    //        {
    //            logDestination = new StringWriter();
    //            consoleWriter.AsyncLocalWriter.Value = logDestination;
    //        }
    //        var msBuildProject = new MsBuildProject(csProjectFile, buildProperties, null, projectCollection);
    //        //bool dependencyBuilt = false;
    //        if (!singleBuild)
    //        {
    //            var csProjectDependencies = msBuildProject.Items.Where(i => i.ItemType == "ProjectReference" && !i.GetMetadataValue("OutputItemType").Equals("Analyzer", StringComparison.InvariantCultureIgnoreCase) && !i.GetMetadataValue("ReferenceOutputAssembly").Equals("false", StringComparison.InvariantCultureIgnoreCase)).Select(e => e.EvaluatedInclude);
    //            var tasks = new List<Task<Exception?>>();
    //            foreach (var _csProj in csProjectDependencies)
    //            {
    //                var csProj = _csProj;
    //                if (!Path.IsPathRooted(csProj))
    //                    csProj = Path.GetFullPath(Path.Combine(projectFolder, csProj));
    //                var task = BuildWithDependencies(csProj!, singleBuild, forceBuild);
    //                //if (!task.IsCompleted)
    //                //{
    //                //    dependencyBuilt = true;
    //                //}
    //                tasks.Add(task);
    //            }
    //            try
    //            {
    //                await Task.WhenAll(tasks).ConfigureAwait(false);
    //            }
    //            catch { }
    //            //var analyzerProjectDependencies = msBuildProject.Items.Where(i => i.ItemType == "ProjectReference" && i.GetMetadataValue("OutputItemType").Equals("Analyzer", StringComparison.InvariantCultureIgnoreCase)).Select(e => e.EvaluatedInclude);
    //            //if this project has a source generator, we need to do dotnet build on it first to make sure source generator run and generate their files
    //            //We know we are not invoked by dotnet itself as it passes --single through our Directory.Build.props
    //            //if (analyzerProjectDependencies.Any())
    //            //{
    //            //    //Console.WriteLine();
    //            //    Console.WriteLine($"Doing dotnet build \"{csProjectFile}\" to run source generator");
    //            //    var c = await $"cd \"{projectFolder}\" && dotnet build /p:NoNetJs=true /p:EmitCompilerGeneratedFiles=true".CLI();
    //            //    Console.WriteLine($"Done dotnet build \"{csProjectFile}\"");
    //            //    if (c.ExitCode != 0)
    //            //    {
    //            //        result = new Exception(c.StdOut);
    //            //        break;
    //            //    }
    //            //}

    //            var taskExceptions = tasks.Where(e => e.Exception != null).SelectMany(e =>
    //            {
    //                if (e.Exception is AggregateException age)
    //                    return age.InnerException != null ? [age.InnerException] : age.InnerExceptions;
    //                return [e.Exception!];
    //            });
    //            var exceptions = tasks.Where(e => e.Result != null).SelectMany(e =>
    //            {
    //                if (e.Result is AggregateException age)
    //                    return age.InnerException != null ? [age.InnerException] : age.InnerExceptions;
    //                return [e.Result!];
    //            });
    //            if (taskExceptions.Any() || exceptions.Any())
    //            {
    //                result = new AggregateException(taskExceptions.Concat(exceptions).ToArray());
    //                break;
    //            }
    //        }
    //        //var sourceFiles = msBuildProject.Items.Where(i => i.ItemType == "Compile").Select(e =>
    //        //{
    //        //    var include = e.EvaluatedInclude;
    //        //    if (Path.IsPathRooted(include))
    //        //        return include;
    //        //    return Path.Join(projectFolder, include);
    //        //});
    //        var wProject = new ProjectWrapper(workspace, projectCollection, codeAnalysisProject, msBuildProject, buildProperties);
    //        var sources = wProject.GetSourceFiles();
    //        var objFolder = msBuildProject.Evaluate("IntermediateOutputPath");
    //        var timeStampFile = $"{objFolder}{Path.DirectorySeparatorChar}NetJsBuild.timestamp";
    //        if (!Path.IsPathRooted(timeStampFile))
    //            timeStampFile = Path.Combine(projectFolder, timeStampFile);
    //        DateTime? lastBuildTime = null;
    //        if (File.Exists(timeStampFile))
    //        {
    //            lastBuildTime = new FileInfo(timeStampFile).LastWriteTime;
    //        }
    //        if (forceBuild /*|| dependencyBuilt*/ ||
    //            lastBuildTime == null ||
    //            sources.Any(s => new FileInfo(s).LastWriteTime > lastBuildTime) ||
    //            MetadataProvider.GetMetadataReference(wProject, out _) == null)
    //        {
    //            Translator translator = default!;
    //            try
    //            {
    //                await maxParallelBuild.WaitAsync().ConfigureAwait(false);
    //                Console.WriteLine($"");
    //                Console.WriteLine($"--------------------------------------------------");
    //                Console.WriteLine($"");
    //                Console.WriteLine($"Building \"{csProjectFile}\"");
    //                translator = new Translator(config, dotnetPath, dotnetVersion, sdkPath, sdkVersion, dataFolder, tempFolder, wProject, new ProjectBinOutputProvider(wProject))
    //                {
    //                    DoEmitDll = !noEmit
    //                };
    //                //translator.LogTo = logWriter;
    //                await Task.Run(async () =>
    //                {
    //                    if (!await translator.Build())
    //                    {
    //                        throw new Exception($"Build Failed \"{csProjectFile}\" {translator.Error}");
    //                    }
    //                }).ConfigureAwait(false);
    //                //if (!await translator.Build().ConfigureAwait(false))
    //                //{
    //                //    throw new Exception("Build Failed");
    //                //}
    //                Console.WriteLine();
    //                Console.WriteLine();
    //                Console.WriteLine($"BUILD \"{csProjectFile}\" SUCCESS!");
    //                Console.WriteLine($"");
    //                Console.WriteLine($"--------------------------------------------------");
    //                Console.WriteLine($"");
    //                if (!File.Exists(timeStampFile))
    //                {
    //                    var dir = Path.GetDirectoryName(timeStampFile)!;
    //                    if (!Directory.Exists(dir))
    //                        Directory.CreateDirectory(dir);
    //                    var fs = File.Create(timeStampFile);
    //                    fs.Flush();
    //                    fs.Close();
    //                }
    //                var fi = new FileInfo(timeStampFile);
    //                fi.LastWriteTime = DateTime.Now;
    //            }
    //            catch (Exception e)
    //            {
    //                var ex = e;
    //                Console.WriteLine();
    //                Console.WriteLine();
    //                Console.WriteLine($"BUILD \"{csProjectFile}\" ERROR!!!");
    //                while (e != null)
    //                {
    //                    Console.WriteLine(e.GetType().FullName);
    //                    Console.WriteLine(e.Message);
    //                    Console.WriteLine(e.StackTrace);
    //                    e = e.InnerException!;
    //                }
    //                Console.WriteLine($"");
    //                Console.WriteLine($"--------------------------------------------------");
    //                Console.WriteLine($"");
    //                result = ex;
    //            }
    //            finally
    //            {
    //                maxParallelBuild.Release();
    //                var projectTempFolder = Path.Combine(tempFolder, wProject.GetName());
    //                var logFile = Path.Combine(projectTempFolder, $"__build.log.txt");
    //                var directory = Path.GetDirectoryName(logFile);
    //                if (!Directory.Exists(directory))
    //                    Directory.CreateDirectory(directory!);
    //                File.WriteAllText(logFile, logDestination.ToString() + "\r\n" + result?.Message + "\r\n" + result?.StackTrace);
    //            }
    //        }
    //        else
    //        {
    //            Console.WriteLine($"Build \"{csProjectFile}\" up to date!");
    //            Console.WriteLine($"BUILD \"{csProjectFile}\" SUCCESS!");
    //            Console.WriteLine($"");
    //            Console.WriteLine($"--------------------------------------------------");
    //            Console.WriteLine($"");
    //        }
    //    } while (false);
    //    tcs.SetResult(result);
    //    return result;
    //}
}

void CleanPackageCache(ParseResult parseResult)
{
    var deSerializer = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
    var metadataProvider = new MetadataProvider(config, dotnetPath, dotnetVersion, sdkPath, sdkVersion, defaultTargetFramework, dataFolder, tempFolder, deSerializer);
    metadataProvider.CleanPackageCache();
}


async Task PullPackageCache(ParseResult parseResult)
{
    string? csProjectFile = null;
    var projectFileInfo = parseResult.GetValue(projectOption);

    if (projectFileInfo != null)
    {
        csProjectFile = projectFileInfo.FullName;
    }
    else
    {
        var projects = Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories);
        var project = (projects.Count() == 1 ? projects.FirstOrDefault() :
        projects.Count() > 1 ? throw new InvalidOperationException($"Multiple project file found in directory {directory}. Specify the one to build using --project") :
        throw new InvalidOperationException($"No project file found in directory {directory}"));
        csProjectFile = project;
    }
    //var csProjectFile = projectFile;
    var workspace = MSBuildWorkspace.Create();
    var projectCollection = new Microsoft.Build.Evaluation.ProjectCollection();
    var codeAnalysisProject = await workspace.OpenProjectAsync(csProjectFile!);
    var msBuildProject = new MsBuildProject(csProjectFile, GetBuildProperties(), null, projectCollection);
    var wProject = new ProjectWrapper(workspace, projectCollection, codeAnalysisProject, msBuildProject, null);

    var metadataProvider = new MetadataProvider(config, dotnetPath, dotnetVersion, sdkPath, sdkVersion, defaultTargetFramework, dataFolder, tempFolder, deSerializer);
    await metadataProvider.ImportPackagesToCache(wProject);
}

void SetConfig(ParseResult parseResult)
{
    var name = parseResult.GetValue(nameConfigOption) ?? "";
    var value = parseResult.GetValue(valueConfigOption) ?? "";
    if (name.Equals(nameof(config.InputPackageSource), StringComparison.InvariantCultureIgnoreCase))
    {
        if (value == "@remote")
            value = "https://raw.githubusercontent.com/sake402/NetJs/master/zpackages";
        config.InputPackageSource = value;
    }
    else if (name.Equals(nameof(config.OutputPackageSink), StringComparison.InvariantCultureIgnoreCase))
    {
        config.OutputPackageSink = value;
    }
    var yaml = serializer.Serialize(config);
    File.WriteAllText(configFile, yaml);
    Console.WriteLine("Done!");
}

void GetConfig(ParseResult parseResult)
{
    var name = parseResult.GetValue(nameConfigOption) ?? "";
    if (name.Equals(nameof(config.InputPackageSource), StringComparison.InvariantCultureIgnoreCase))
        Console.WriteLine(config.InputPackageSource);
    else if (name.Equals(nameof(config.OutputPackageSink), StringComparison.InvariantCultureIgnoreCase))
        Console.WriteLine(config.OutputPackageSink);
    Console.WriteLine("Done!");
}

async Task<GlobalCompilationVisitor> BuildGlobalContext(ParseResult parseResult)
{
    string? csProjectFile = GetCsProjFile(parseResult);
    var workspace = MSBuildWorkspace.Create();
    var buildProperties = parseResult.GetValue(propertiesOption);
    var projectCollection = new Microsoft.Build.Evaluation.ProjectCollection();
    var codeAnalysisProject = workspace.CurrentSolution.Projects.FirstOrDefault(f => f.FilePath?.Equals(csProjectFile, StringComparison.InvariantCultureIgnoreCase) ?? false) ?? await workspace.OpenProjectAsync(csProjectFile!);
    var msBuildProject = new MsBuildProject(csProjectFile, buildProperties, null, projectCollection);
    var wProject = new ProjectWrapper(workspace, projectCollection, codeAnalysisProject, msBuildProject, buildProperties);
    var metadataProvider = new MetadataProvider(config, dotnetPath, dotnetVersion, sdkPath, sdkVersion, defaultTargetFramework, dataFolder, tempFolder, deSerializer);
    List<MetadataReference> sortedReferences = new();
    List<string> symbolFiles = new();
    List<string> staticWebAssets = new();

    var binPath = wProject.GetOutputPath();
    var jsdll = $"{binPath}{Path.DirectorySeparatorChar}{wProject.GetAssemblyName()}.js.dll";
    var dll = $"{binPath}{Path.DirectorySeparatorChar}{wProject.GetAssemblyName()}.dll";
    var symbol = $"{binPath}{Path.DirectorySeparatorChar}{wProject.GetAssemblyName()}.Symbols.yaml";
    if (File.Exists(jsdll))
    {
        sortedReferences.Add(MetadataReference.CreateFromFile(jsdll));
    }
    else if (File.Exists(dll))
    {
        sortedReferences.Add(MetadataReference.CreateFromFile(dll));
    }
    if (File.Exists(symbol))
    {
        symbolFiles.Add(symbol);
    }

    var csCompilation = await metadataProvider.CreateCompilation(wProject, [], [], null, sortedReferences, symbolFiles, staticWebAssets);
    var isSystemPrivateCoreLib = wProject.GetAssemblyName() == "NetJs.System.Private.CoreLib";
    var importedNames = symbolFiles.Select(s => deSerializer.Deserialize<SymbolDescriptor>(File.ReadAllText(s))).ToList();
    var outputProvider = new ProjectBinOutputProvider(wProject);
    var global = new GlobalCompilationVisitor(csCompilation, wProject, outputProvider, isSystemPrivateCoreLib, importedNames, compilationAssemblyIsEmpty: true);
    return global;
}

async Task PrintPathToRoot(ParseResult parseResult)
{
    var handle = parseResult.GetValue(handleOption);
    var global = await BuildGlobalContext(parseResult);
    var staticAnalyzer = new StaticAnalysisMarkAndSweepTrimmer(global);

    if (handle == 0)
    {
        while (true)
        {
            Console.WriteLine("");
            Console.Write("Enter symbol handle >");
            var command = Console.ReadLine();
            if (command == null)
                continue;
            else if (command.Equals("garbage on", StringComparison.InvariantCultureIgnoreCase) || command.Equals("garbage", StringComparison.InvariantCultureIgnoreCase))
            {
                staticAnalyzer.Initialize();
                staticAnalyzer.GarbageSymbols();
                Console.Write("Garbaged!");
                continue;
            }
            else if (command.Equals("garbage off", StringComparison.InvariantCultureIgnoreCase))
            {
                staticAnalyzer.Initialize();
                Console.Write("Garbage Off!");
                continue;
            }
            else if (command.StartsWith("remove") && ulong.TryParse(command.AsSpan()[7..], out var removeHandle))
            {
                staticAnalyzer.ForceRemove.Add(removeHandle);
            }
            else if (command == "noremove")
            {
                staticAnalyzer.ForceRemove.Clear();
            }
            else if (command == "q" || command == "exit")
                break;
            if (ulong.TryParse(command, out handle))
            {
                staticAnalyzer.PrintPathToRoot(handle);
            }
        }
    }
    else
        staticAnalyzer.PrintPathToRoot(handle);
}

async Task ProfiledTrimming(ParseResult parseResult)
{
    var global = await BuildGlobalContext(parseResult);

    do
    {
        try
        {
            var staticAnalyzer = new StaticAnalysisMarkAndSweepTrimmer(global);
            var outputProvider = new ProjectBinOutputProvider(global.Project);
            outputProvider.NoClean();

            var builder = WebApplication.CreateBuilder(args);
            var app = builder.Build();
            // 1. Enable the WebSocket middleware
            app.UseWebSockets(new WebSocketOptions
            {
                KeepAliveInterval = TimeSpan.FromSeconds(30) // Prevents connections from dropping idle
            });
            int handlesKept = 0;
            app.Map("/$profile", async context =>
            {
                // Check if the incoming request is actually a WebSocket upgrade request
                if (!context.WebSockets.IsWebSocketRequest)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }

                using WebSocket webSocket = await context.WebSockets.AcceptWebSocketAsync();
                var buffer = new byte[1024 * 4]; // 4KB buffer for chunks

                while (webSocket.State == WebSocketState.Open)
                {
                    var result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                    }
                    else if (result.MessageType == WebSocketMessageType.Text)
                    {
                        var text = Encoding.UTF8.GetString(new ArraySegment<byte>(buffer, 0, result.Count));
                        var iHandles = text.Split(',').Select(h => ulong.Parse(h)).ToList();
                        foreach (var ih in iHandles)
                        {
                            staticAnalyzer.Keep(ih);
                            handlesKept++;
                        }
                        Console.Write("\rPress Enter to begin trimming..." + handlesKept + " of " + staticAnalyzer.SymbolsCount);
                    }
                }
            });
            app.Run("http://127.0.0.1:54321");
            Console.WriteLine("Press Enter to begin trimming.");
            Console.ReadLine();
            //Console.WriteLine("");
            //Console.Write("Paste traced handles >");
            //var paste = Console.ReadLine();
            //IEnumerable<ulong> iHandles;
            //if (paste == "#clipboard")
            //{
            //    var handles = (await ClipboardService.GetTextAsync())!.Split([' ', ',']);
            //    iHandles = handles.Select(h => ulong.Parse(h)).ToList();
            //}
            //else
            //{
            //    var handles = Console.ReadLine()!.Split([' ', ',']);
            //    iHandles = handles.Select(h => ulong.Parse(h)).ToList();
            //}

            //foreach (var ih in iHandles)
            //{
            //    staticAnalyzer.Keep(ih);
            //}

            var jsFiles = Directory.GetFiles(outputProvider.OutputPath, "*.js", SearchOption.AllDirectories).Where(e => !e.EndsWith(".trimmed.js") && !e.EndsWith(".min.js"));
            await staticAnalyzer.RunTrimming(outputProvider, jsFiles, runGarbageSymbols: false, trimMainAssembly: true, trimTraces: ["TRACE", "DEBUG"]);
            Console.WriteLine("Done!");
        }
        catch (Exception e)
        {
            Console.WriteLine(e.Message);
        }
    } while (true);
}

Task Serve(ParseResult parseResult)
{
    int port = parseResult.GetValue(servePortOption);
    bool open = parseResult.GetValue(serveOpenBrowserOption);
    var folder = parseResult.GetValue(serveDirectoryOption);
    if (folder == null)
    {
        folder = Directory.GetCurrentDirectory();
        var files = Directory.GetFiles(folder, "*.csproj", SearchOption.TopDirectoryOnly);
        if (files.Any())
        {
            var indexHtml = Directory.GetFiles(folder, "NetJs.Boot.js", SearchOption.AllDirectories)
                .Where(e => (e.Contains("\\Debug\\") || e.Contains("/Debug/")) && (e.Contains("\\wwwroot\\") || e.Contains("/wwwroot/")))
                .OrderBy(e => new FileInfo(e).LastWriteTime)
                .LastOrDefault();
            if (indexHtml != null)
            {
                folder = Path.GetDirectoryName(indexHtml);
            }
        }
    }
    Console.WriteLine($"Serving from \"{folder}\"");
    var server = new McMaster.DotNet.Serve.SimpleServer(new McMaster.DotNet.Serve.CommandLineOptions()
    {
        Port = port == 0 ? null : port,
        OpenBrowser = (open, "")
    }, McMaster.Extensions.CommandLineUtils.PhysicalConsole.Singleton, folder);
    return server.RunAsync(CancellationToken.None);
}


async Task NugetPack(ParseResult parseResult, CancellationToken cancellationToken)
{
    await ForEachProject(parseResult, async (context) =>
    {
        if (context.Project.Evaluate("IsPackable").FirstOrDefault() != "true")
        {
            return;
        }
        Console.WriteLine("");
        Console.WriteLine("-----------------------------------------------");
        Console.WriteLine($"Packing \"{context.CsProjectFile}\"");
        var apiKey = Environment.GetEnvironmentVariable("NETJS_NUGET_API_KEY", EnvironmentVariableTarget.Machine);
        var create = $"dotnet pack --no-restore --no-build \"{Path.GetFileName(context.CsProjectFile)}\"";
        string? packagePath = null;
        var result = await create.CLI(workingDirectory: context.ProjectFolder, onOutput: (e) =>
        {
            Console.Write("dotnet pack: ");
            Console.WriteLine(e);
            var ee = e.Trim();
            if (ee.StartsWith("Successfully created package") && ee.EndsWith(".nupkg'."))
            {
                var startPathIndex = ee.IndexOf('\'');
                if (startPathIndex > 0)
                {
                    packagePath = ee.Substring(startPathIndex + 1, ee.Length - startPathIndex - 3);
                }
            }
        });
        if (result.ExitCode == 0)
        {
            var packageFilePath = $"{Path.GetFullPath(context.Project.GetOutputPath() + "..")}{Path.DirectorySeparatorChar}{context.Project.Evaluate("PackageId").FirstOrDefault() ?? context.Project.GetName()}.{context.Project.Evaluate("Version").FirstOrDefault()}.nupkg";
            if (packagePath != null && !File.Exists(packageFilePath))
            {
                packageFilePath = packagePath;
            }
            if (!string.IsNullOrEmpty(packageFilePath) && File.Exists(Path.Combine(packageFilePath)))
            {
                var push = $"dotnet nuget push \"{packageFilePath}\" -s nuget.org -k {apiKey} --skip-duplicate";
                result = await push.CLI(onOutput: (e) =>
                {
                    Console.Write("dotnet nuget push: ");
                    Console.WriteLine(e);
                });
            }
            else
            {
                Console.WriteLine($"Package not found at \"{packageFilePath}\"");
            }
        }
    }, fallbackConfiguration: "Release");
}