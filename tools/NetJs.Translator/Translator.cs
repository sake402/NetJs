using LivingThing.Core.Frameworks.Common.OneOf;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using NetJs.Translator.CSharpToJavascript;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace NetJs.Translator
{
    public partial class Translator
    {
        Config _config;
        string _dotnetPath;
        string _dotnetVersion;
        string _dotnetSdkPath;
        string _dotnetSdkVersion;
        string _defaultTargetFramework;
        IProject _project;
        IProjectOutputProvider _output;
        Random random;
        public IEnumerable<IIncrementalGenerator>? SourceGenerators { get; set; }
        //public TextWriter? LogTo { get; set; }
        string _tempFolder;
        string _datFolder;

        MetadataProvider metadataProvider = default!;
        CSharpCompilation csCompilation = default!;

        IEnumerable<string> globalUsings = Enumerable.Empty<string>();
        IEnumerable<string> sourceFiles = Enumerable.Empty<string>();
        IEnumerable<string> contentFiles = Enumerable.Empty<string>();
        IEnumerable<string> linkerFiles = Enumerable.Empty<string>();
        IEnumerable<string> embeddedFiles = Enumerable.Empty<string>();
        string wwwrootFolder;
        IEnumerable<string> wwwrootFiles = Enumerable.Empty<string>();
        string? indexFile;
        bool isRazorProject;
        bool isRCL;

        static ISerializer? serializer; //make static so we can reuse, if doing multiple build
        static IDeserializer? deSerializer;

        //ResXResourceReader;
        bool isSystemPrivateCoreLib;
        string projectTempFolder;

        public Translator(
            Config config,
            string dotnetPath,
            string dotnetVersion,
            string dotnetSdkPath,
            string dotnetSdkVersion,
            string defaultTargetFramework,
            string dataFolder,
            string tempFolder,
            IProject project,
            IProjectOutputProvider output)
        {
            this._config = config;
            this._dotnetPath = dotnetPath;
            this._dotnetVersion = dotnetVersion;
            this._dotnetSdkPath = dotnetSdkPath;
            this._dotnetSdkVersion = dotnetSdkVersion;
            _defaultTargetFramework = defaultTargetFramework;
            this._project = project;
            this._output = output;
            _datFolder = dataFolder;
            _tempFolder = tempFolder;
            random = new Random();
            globalUsings = project.GetGlobalUsings();
            sourceFiles = project.GetSourceFiles();
            contentFiles = project.GetContentFiles();
            linkerFiles = project.GetLinkerFiles();
            embeddedFiles = project.GetEmbeddedFiles();
            serializer ??= new StaticSerializerBuilder(new YamlSerializationContext())
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .Build();
            deSerializer ??= new StaticDeserializerBuilder(new YamlSerializationContext())
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .IgnoreUnmatchedProperties()
                .Build();
            isSystemPrivateCoreLib = project.GetAssemblyName() == "NetJs.System.Private.CoreLib";
            projectTempFolder = Path.Combine(_tempFolder, project.GetName(), project.GetTargetFramework());
            wwwrootFolder = project.GetFolder() + Path.DirectorySeparatorChar + "wwwroot" + Path.DirectorySeparatorChar;
            wwwrootFiles = contentFiles.Where(e => e.StartsWith(wwwrootFolder)).ToList();
            indexFile = wwwrootFiles.SingleOrDefault(e => e.EndsWith("wwwroot" + Path.DirectorySeparatorChar + "index.html"));
            isRazorProject = project.SDK.EndsWith(".Razor");
            isRCL = isRazorProject && indexFile == null;
        }

        List<MetadataReference> sortedReferences = new();
        List<string> symbolFiles = new();
        List<string> staticWebAssets = new();
        SyntaxTree[] syntaxTrees = Array.Empty<SyntaxTree>();
        List<(string FilePath, string SourceCode)> sources = new();

        MemoryStream? dllStream;
        MemoryStream? pdbStream;
        MemoryStream? docStream;
        EmitResult? emitResult;

        GlobalCompilationVisitor global = default!;
        ReflectionMetadataBuilder metadataBuilder = default!;

        List<OneOf<(string, string), (string, Stream)>> packages = new();
        List<string> sortedOutputtedJsFiles = new();
        List<Task> pendingTask = new();

        void Clean()
        {
            //Delete all existing files first, we want to check for filename duplicates since this is a flat directory structure
            if (!Directory.Exists(projectTempFolder))
                Directory.CreateDirectory(projectTempFolder);

            $"Cleaning".Profile(() =>
            {
                var files = Directory.GetFiles(projectTempFolder);
                foreach (var f in files)
                    File.Delete(f);
            });
        }

        Task PreBuildSyntaxTree()
        {
            var csFiles = sourceFiles.Where(e => e.EndsWith(".cs")).ToList();
            return $"Prebuilding Syntax Tree".ProfileAsync(async () =>
            {
                csCompilation = await metadataProvider.CreateCompilation(_project, csFiles.ToArray(), null, globalUsings, sortedReferences, null, null);
                syntaxTrees = csCompilation.SyntaxTrees.ToArray();
            });
        }

        Task RewiteFirstPass()
        {
            return $"Rewriting.1".ProfileAsync(async () =>
            {
                Parallel.ForEach(syntaxTrees.Select((tree, i) => (tree, i)), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, tree =>
                {
                    var visitor = new FirstPassRewriter();
                    var newTree = (((CSharpSyntaxNode)tree.tree.GetRoot()).Accept(visitor))
                    !.SyntaxTree
                    .WithFilePath(tree.tree.FilePath);
                    syntaxTrees[tree.i] = newTree;
                });
                sortedReferences.Clear();
                csCompilation = await metadataProvider.CreateCompilation(_project, syntaxTrees.Select(c => c.FilePath).ToArray(), syntaxTrees.Select(c => c.GetText().ToString()).ToArray(), null, sortedReferences, null, null);
                syntaxTrees = csCompilation.SyntaxTrees.ToArray();
            });
        }

        Task RewiteSecondPass()
        {
            var workspace = new AdhocWorkspace();
            return $"Rewriting.2".ProfileAsync(async () =>
            {
                var partialClassGroupings = syntaxTrees
                    .SelectMany(s => s.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
                    .GroupBy(t => t.CreateFullMemberName()!)
                    .ToDictionary(e => e.Key, e => e.ToList());
                Parallel.ForEach(syntaxTrees.Select((tree, i) => (tree, i)), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, tree =>
                {
                    var visitor = new SecondPassRewriter(csCompilation, tree.tree, partialClassGroupings);
                    //var unformattedTree = ((CSharpSyntaxNode)tree.tree.GetRoot()).Accept(visitor)!;

                    var newTree = ((CSharpSyntaxNode)tree.tree.GetRoot()).Accept(visitor)
                    //!.NormalizeWhitespace()
                    !.SyntaxTree
                    .WithFilePath(tree.tree.FilePath);

                    //var newTree = Microsoft.CodeAnalysis.Formatting.Formatter.Format(unformattedTree, workspace)
                    //!.SyntaxTree
                    //.WithFilePath(tree.tree.FilePath); 

                    var sourceCode = newTree.GetText().ToString();
                    ////Regex transform block comments to line comments (Extremely fast preprocessing)
                    //string sanitizedSource = Regex.Replace(sourceCode, @"/\*\*([\s\S]*?)\*/", m =>
                    //{
                    //    var lines = m.Groups[1].Value.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                    //    return string.Join(Environment.NewLine, lines.Select(l => "/// " + l.TrimStart(' ', '*')));
                    //});
                    //newTree = CSharpSyntaxTree.ParseText(sanitizedSource);
                    //sourceCode = newTree.GetRoot().NormalizeWhitespace().ToFullString();


                    var typesInTree = newTree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>();
                    foreach (var t in typesInTree)
                    {
                        var name = t.CreateFullMemberName()!;
                        var partials = partialClassGroupings[name];
                        foreach (var partial in partials)
                        {
                            if (partial.HasAnyAttribute([typeof(VerbatimReplacementAttribute).FullName!], out var atts))
                            {
                                var att = atts.Single().Value;
                                foreach (var a in att)
                                {
                                    var pattern = (a.ArgumentList!.Arguments[0].Expression as LiteralExpressionSyntax)?.Token.ValueText;
                                    var replace = (a.ArgumentList!.Arguments[1].Expression as LiteralExpressionSyntax)?.Token.ValueText;
                                    if (pattern != null && replace != null)
                                    {
                                        sourceCode = sourceCode.Replace(pattern, replace);
                                    }
                                }
                            }
                        }
                    }
                    //var path = project.DirectoryPath.GetRelativePath(newTree.FilePath);
                    //var tempFile = Path.Combine(TempFolder, path);
                    var tempFile = Path.Combine(projectTempFolder, Path.GetFileName(newTree.FilePath));
                    int ix = 1;
                    lock (typeof(Translator))
                    {
                        var ext = Path.GetExtension(tempFile);
                        var dir = Path.GetDirectoryName(tempFile);
                        var fileName = Path.GetFileNameWithoutExtension(tempFile);
                        var iTempFile = tempFile;
                        while (File.Exists(iTempFile))
                        {
                            iTempFile = dir + Path.DirectorySeparatorChar + fileName + ix.ToString() + ext;
                            ix++;
                        }
                        tempFile = iTempFile;
                        var directory = Path.GetDirectoryName(tempFile)!;
                        if (!Directory.Exists(directory))
                            Directory.CreateDirectory(directory);
                        File.WriteAllText(tempFile, sourceCode);
                        //sources[tree.i] = (tempFile, sourceCode);
                        sources.Add((tempFile, sourceCode));
                    }
                });
            });
        }

        void RunResXGenerator()
        {
            var packegeReferences = _project.Evaluate("PackageReference", true);
            if (!packegeReferences.Contains("Microsoft.CodeAnalysis.ResxSourceGenerator"))
            {
                //var resourceFiles = contentFiles.Where(e => e.EndsWith(".resx")).ToArray();
                var rootNamespace = _project.GetRootNamespace();
                var rSources = ResXGenerator.GenerateStaticResource(null, _project.GetName(useNetJsFormat: false), _project.DirectoryPath, useNamespace: (srFile) =>
                {
                    var folder = Path.GetRelativePath(_project.DirectoryPath, Path.GetDirectoryName(srFile)!);
                    var ns = folder.TrimStart('.', '/', '\\').Replace("/", ".").Replace("\\", ".");
                    return rootNamespace + "." + ns;
                });
                foreach (var source in rSources)
                    sources.Add((source.Item1, source.Item2));
            }
        }

        Task ReBuildSyntaxTree()
        {
            return $"Rebuilding Syntax Tree".ProfileAsync(async () =>
            {
                sortedReferences.Clear();
                symbolFiles.Clear();
                csCompilation = await metadataProvider.CreateCompilation(_project, sources.Select(s => s.FilePath).ToArray(), sources.Select(s => s.SourceCode).ToArray(), null, sortedReferences, symbolFiles, staticWebAssets);
                //var errors = csCompilation.GetDiagnostics().Where(e => e.Severity == DiagnosticSeverity.Error);
            });
        }

        void RunSourceGenerators()
        {
            if (SourceGenerators != null)
            {
                $"Running source generators".Profile(() =>
                {
                    var genDriver = CSharpGeneratorDriver.Create(SourceGenerators.ToArray());
                    genDriver.RunGeneratorsAndUpdateCompilation(csCompilation, out var newCompilation, out var diagnostics);
                    csCompilation = (CSharpCompilation)newCompilation;
                });
            }
        }

        public bool DoEmitDll { get; set; } = true;
        bool EmitDll()
        {
            if (!DoEmitDll)
                return true;
            $"Emit dll".Profile(() =>
            {
                dllStream = new MemoryStream();
                pdbStream = new MemoryStream();
                docStream = new MemoryStream();
                emitResult = csCompilation.Emit(dllStream, pdbStream, docStream, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
            });

            if (!emitResult!.Success)
            {
                Console.WriteLine("");
                Console.WriteLine("Compilation failed!");
                foreach (var diagnostic in emitResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
                {
                    Console.Error.WriteLine(diagnostic.ToString());
                    Error += "Error Building " + _project.FullPath + Environment.NewLine + diagnostic.ToString() + Environment.NewLine;
                }
                return false;
            }

            return true;
        }

        static ConcurrentDictionary<string, SymbolDescriptor> _cachedSymbolDescriptors = new ConcurrentDictionary<string, SymbolDescriptor>();
        void PrepareToTranspile()
        {
            $"Preparing to transpile".Profile(() =>
            {
                List<SymbolDescriptor> importedNames = default!;
                $"Unpacking symbol descriptors".Profile(() =>
                {
                    importedNames = new List<SymbolDescriptor>();
                    foreach (var file in symbolFiles)
                    {
                        var symbol = _cachedSymbolDescriptors.GetOrAdd(file, (file) =>
                        {
                            using var reader = new StreamReader(file);
                            return deSerializer!.Deserialize<SymbolDescriptor>(reader);
                        });
                        importedNames.Add(symbol);
                    }
                    //importedNames = symbolFiles
                    //    .AsParallel()
                    //    //.WithDegreeOfParallelism(8)
                    //    .Select(file =>
                    //    {
                    //        using var reader = new StreamReader(file);
                    //        return deSerializer!.Deserialize<SymbolDescriptor>(reader);
                    //    })
                    //    .ToList();
                    //importedNames = symbolFiles.Select(s => deSerializer.Deserialize<SymbolDescriptor>(File.ReadAllText(s))).ToList();
                });
                global = new GlobalCompilationVisitor(csCompilation, _project, _output, isSystemPrivateCoreLib, importedNames);
                metadataBuilder = new ReflectionMetadataBuilder(global, isSystemPrivateCoreLib, contentFiles.Where(e => e.EndsWith(".resx")).ToArray(), embeddedFiles.ToArray());
                $"Initializing metadata".Profile(() =>
                {
                    metadataBuilder.InitializeForAssembly(csCompilation.Assembly);
                });
                global.Reflection = metadataBuilder;
            });
        }

        void Transpile()
        {
            //var partialClassGroupings = csCompilation.SyntaxTrees
            //    .SelectMany(s => s.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Where(e => e.Parent is not BaseTypeDeclarationSyntax))
            //    .GroupBy(t => t.CreateFullMemberName()!)
            //    .ToDictionary(e => e.Key, e => e.ToList());
            //Parallel.ForEach(partialClassGroupings.Select((partial, i) => (partial, i)), new ParallelOptions { MaxDegreeOfParallelism = 1/* Environment.ProcessorCount*/ }, (partial) =>
            //{
            //    var tree = partial.partial.Value.First().SyntaxTree;
            //    $"{partial.i + 1}/{partialClassGroupings.Count}. Transpiling \"{tree.FilePath}\"".Profile(() =>
            //    {
            //        var visitor = new TranslatorSyntaxVisitor(global, tree);
            //        ((CSharpSyntaxNode)tree.GetRoot()).Accept(visitor);
            //        global.Visitors[tree] = visitor;
            //    });
            //});
            Parallel.ForEach(csCompilation.SyntaxTrees.Select((tree, i) => (tree, i)), new ParallelOptions
            {
#if DEBUG
                MaxDegreeOfParallelism = 1
#else
                MaxDegreeOfParallelism = Environment.ProcessorCount
#endif
            }, (tree) =>
            {
                $"{tree.i + 1}/{csCompilation.SyntaxTrees.Length}. Transpiling \"{tree.tree.FilePath}\"".Profile(() =>
                {
                    var visitor = new TranslatorSyntaxVisitor(global, tree.tree);
                    ((CSharpSyntaxNode)tree.tree.GetRoot()).Accept(visitor);
                    lock (global.Visitors)
                    {
                        global.Visitors[tree.tree] = visitor;
                    }
                });
            });
        }

        void WriteOwnMetadataToDisk()
        {
            if (dllStream != null && pdbStream != null && docStream != null)
            {
                "Writing metadata to disk".Profile(() =>
                {
                    //output the dll and pdb
                    dllStream.Position = 0;
                    pdbStream.Position = 0;
                    docStream.Position = 0;
                    var packageYamlStream = new MemoryStream(Encoding.UTF8.GetBytes(serializer.Serialize(new PackageModel()
                    {
                        Dependencies = sortedReferences.Select(s =>
                        {
                            var ret = Path.GetFileNameWithoutExtension(s.Display)!;
                            if (ret.EndsWith(".js"))
                                ret = Path.GetFileNameWithoutExtension(ret);
                            return new PackageDependencyModel()
                            {
                                Name = ret
                            };
                        })!
                    })));
                    packageYamlStream.Position = 0;
                    pendingTask.Add(_output.Output(global, _project.GetAssemblyName() + ".js.dll", dllStream));
                    pendingTask.Add(_output.Output(global, _project.GetAssemblyName() + ".js.pdb", pdbStream));
                    pendingTask.Add(_output.Output(global, _project.GetAssemblyName() + ".js.xml", docStream));
                    pendingTask.Add(_output.Output(global, "package.yaml", packageYamlStream));

                    packages.Add((_project.GetAssemblyName() + ".js.dll", dllStream));
                    packages.Add((_project.GetAssemblyName() + ".js.pdb", pdbStream));
                    packages.Add((_project.GetAssemblyName() + ".js.xml", docStream));
                    packageYamlStream.Position = 0;
                    packages.Add(("package.yaml", packageYamlStream));
                });
            }
        }

        void CopyDependencies()
        {
            if (global.MainEntry != null || _project.Evaluate("CopyLocalLockFileAssemblies").LastOrDefault() == "true")
            {
                "Copy dependencies".Profile(() =>
                {
                    var sortedReferenceName = sortedReferences.SelectMany(s =>
                    {
                        var ret = Path.GetFileNameWithoutExtension(s.Display)!;
                        if (ret.EndsWith(".js"))
                            ret = Path.GetFileNameWithoutExtension(ret);
                        var ret2 = !ret.StartsWith(Constants.ProjectName) ? Constants.ProjectName + "." + ret : ret.Substring(Constants.ProjectName.Length + 1);
                        return (string[])[ret, ret2];
                    }).ToHashSet();
                    HashSet<string> seenFolder = new();
                    var contentFolderPattern1 = $"{Path.DirectorySeparatorChar}wwwroot{Path.DirectorySeparatorChar}_content{Path.DirectorySeparatorChar}";
                    var contentFolderPattern2 = $"{Path.DirectorySeparatorChar}staticwebassets{Path.DirectorySeparatorChar}_content{Path.DirectorySeparatorChar}";
                    var frameworkFolderPattern1 = $"{Path.DirectorySeparatorChar}wwwroot{Path.DirectorySeparatorChar}_framework{Path.DirectorySeparatorChar}";
                    var frameworkFolderPattern2 = $"{Path.DirectorySeparatorChar}staticwebassets{Path.DirectorySeparatorChar}_framework{Path.DirectorySeparatorChar}";
                    var staticWebAssetsFolder = sortedReferences.Select(_ref => Path.GetDirectoryName(_ref.Display)).Concat(staticWebAssets);
                    //copy the wwwroot folder in every reference over to this wwwroot folder
                    foreach (var assetFolder in staticWebAssetsFolder)
                    {
                        //var assetFolder = Path.GetDirectoryName(_ref.Display);
                        if (!seenFolder.Add(assetFolder!))
                            continue;
                        if (Directory.Exists(assetFolder))
                        {
                            var files = Directory.EnumerateFiles(assetFolder, "*.*", SearchOption.AllDirectories);
                            foreach (var file in files)
                            {
                                bool isFrameworkFile = false;
                                bool isBootFile = false;
                                bool isContentFile = file.Contains(contentFolderPattern1) || file.Contains(contentFolderPattern2);
                                if (file.Contains(frameworkFolderPattern1) || file.Contains(frameworkFolderPattern2))
                                {
                                    isFrameworkFile = true;
                                    isContentFile = false;
                                }
                                else if (file.EndsWith($"{Path.DirectorySeparatorChar}NetJs.Boot.js"))
                                {
                                    isBootFile = true;
                                    isContentFile = false;
                                }
                                var fileName = Path.GetFileNameWithoutExtension(file);
                                while (fileName.EndsWith(".js") || fileName.EndsWith(".css") || fileName.EndsWith(".min"))
                                    fileName = Path.GetFileNameWithoutExtension(fileName);
                                if (fileName.EndsWith(".Symbols"))
                                {
                                    fileName = Path.GetFileNameWithoutExtension(fileName);
                                }
                                var extension = Path.GetExtension(file).ToLower();
                                if (extension != ".dll" &&
                                    extension != ".pdb" &&
                                    extension != ".xml" &&
                                    extension != ".yaml" &&
                                    extension != ".js" &&
                                    extension != ".css" &&
                                    extension != ".html" &&
                                    !file.Contains(contentFolderPattern1) &&
                                    !file.Contains(contentFolderPattern2))
                                    continue;
                                if (isContentFile)
                                {
                                    var index = file.IndexOf(contentFolderPattern1);
                                    if (index > 0)
                                    {
                                        var assemblyName = file.Substring(index + contentFolderPattern1.Length).Split('/', '\\')[0];
                                        if (!sortedReferenceName.Contains(assemblyName))
                                            continue;
                                    }
                                    index = file.IndexOf(contentFolderPattern2);
                                    if (index > 0)
                                    {
                                        var assemblyName = file.Substring(index + contentFolderPattern2.Length).Split('/', '\\')[0];
                                        if (!sortedReferenceName.Contains(assemblyName))
                                            continue;
                                    }
                                }
                                else if (!isFrameworkFile && !isBootFile)
                                {
                                    if ((extension == ".dll" || extension == ".pdb" || extension == ".xml" || extension == ".yaml" || extension == ".js") && !sortedReferenceName.Contains(fileName))
                                    {
                                        continue;
                                    }
                                }
                                var relativePath = Path.GetRelativePath(assetFolder, file);
                                if (assetFolder.EndsWith($"{Path.DirectorySeparatorChar}staticwebassets"))
                                {
                                    relativePath = $"wwwroot{Path.DirectorySeparatorChar}{relativePath}";
                                }
                                if (isFrameworkFile)
                                {
                                    relativePath = $"wwwroot{Path.DirectorySeparatorChar}_framework{Path.DirectorySeparatorChar}{Path.GetFileName(relativePath)}";
                                }
                                pendingTask.Add(_output.Output(global, relativePath, file));
                                if (extension == ".js" &&
                                    !file.EndsWith(".min.js") &&
                                    !file.EndsWith(".trimmed.js") &&
                                    !file.EndsWith(".trimmed.min.js") &&
                                    !isContentFile &&
                                    !sortedOutputtedJsFiles.Contains(relativePath))
                                {
                                    if (indexFile != null && //skip copy these default blazor files
                                        (relativePath == "dotnet.js" ||
                                        relativePath == "dotnet.native.js" ||
                                        relativePath == "dotnet.runtime.js" ||
                                        relativePath == $"wwwroot{Path.DirectorySeparatorChar}dotnet.native.js" ||
                                        relativePath == $"wwwroot{Path.DirectorySeparatorChar}dotnet.runtime.js" ||
                                        relativePath == $"wwwroot{Path.DirectorySeparatorChar}service-worker-assets.js" ||
                                        relativePath == $"wwwroot{Path.DirectorySeparatorChar}service-worker.js" ||
                                        relativePath == $"wwwroot{Path.DirectorySeparatorChar}service-worker.published.js" ||
                                        relativePath == $"wwwroot{Path.DirectorySeparatorChar}_framework{Path.DirectorySeparatorChar}dotnet.js" ||
                                        relativePath == $"wwwroot{Path.DirectorySeparatorChar}_framework{Path.DirectorySeparatorChar}blazor.webassembly.js" ||
                                        relativePath.StartsWith($"wwwroot{Path.DirectorySeparatorChar}_framework{Path.DirectorySeparatorChar}dotnet.native.") ||
                                        relativePath.StartsWith($"wwwroot{Path.DirectorySeparatorChar}_framework{Path.DirectorySeparatorChar}dotnet.runtime.")))
                                        continue;
                                    if (fileName == _project.GetName())
                                        continue;
                                    sortedOutputtedJsFiles.Add(relativePath);
                                }
                            }
                        }
                    }
                    var referenceOrder = sortedReferences
                        .Select((refItem, index) =>
                        {
                            var name = Path.GetFileNameWithoutExtension(refItem.Display!);
                            if (name.EndsWith(".js"))
                                name = Path.GetFileNameWithoutExtension(name);
                            return new { Name = name, Index = index };
                        })
                        .ToDictionary(x => x.Name, x => x.Index);
                    sortedOutputtedJsFiles.Sort((a, b) =>
                    {
                        string fileNameA = Path.GetFileNameWithoutExtension(a);
                        string fileNameB = Path.GetFileNameWithoutExtension(b);

                        // Default to int.MinValue so missing items get sorted to the very front
                        int indexA = referenceOrder.TryGetValue(fileNameA, out int idxA) ? idxA : int.MinValue;
                        int indexB = referenceOrder.TryGetValue(fileNameB, out int idxB) ? idxB : int.MinValue;

                        return indexA.CompareTo(indexB);
                    });
                });
            }
        }

        void CopyOwnAssets()
        {
            "Copy own assets".Profile(() =>
            {
                foreach (var file in wwwrootFiles)
                {
                    var relativePath = Path.GetRelativePath(_project.GetFolder(), file);
                    var outputPath = !relativePath.StartsWith(Constants.OutputFolderName + Path.DirectorySeparatorChar) ? Constants.OutputFolderName + Path.DirectorySeparatorChar + relativePath : relativePath;
                    if (isRCL)
                    {
                        outputPath = outputPath.Replace("wwwroot" + Path.DirectorySeparatorChar, $"wwwroot{Path.DirectorySeparatorChar}_content{Path.DirectorySeparatorChar}{_project.GetName(useNetJsFormat: false)}{Path.DirectorySeparatorChar}");
                    }
                    packages.Add((outputPath, file));
                    pendingTask.Add(_output.Output(global, outputPath, file));
                }

                var scopedCssBundles = contentFiles.Where(e => !e.StartsWith(wwwrootFolder) && e.EndsWith(".styles.css"));
                foreach (var file in scopedCssBundles)
                {
                    var relativePath = Path.GetRelativePath(_project.GetFolder(), file);
                    var outputPath = $"wwwroot{Path.DirectorySeparatorChar}{Path.GetFileName(file)}";
                    if (isRCL)
                    {
                        outputPath = outputPath.Replace("wwwroot" + Path.DirectorySeparatorChar, $"wwwroot{Path.DirectorySeparatorChar}_content{Path.DirectorySeparatorChar}{_project.GetName(useNetJsFormat: false)}{Path.DirectorySeparatorChar}");
                    }
                    packages.Add((outputPath, file));
                    pendingTask.Add(_output.Output(global, outputPath, file));
                }
            });
        }

        void WriteTranslatedJsToDisk()
        {
            "Write js to disk".Profile(() =>
            {
                HashSet<INamedTypeSymbol> outputted = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
                HashSet<INamedTypeSymbol> outputting = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
                HashSet<INamedTypeSymbol> stubbed = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
                void SortedOutputBuild(INamedTypeSymbol root, INamedTypeSymbol symbol, StringBuilder stringBuilder, int formatTabs, ref bool dependsOnSelf)
                {
                    if (global.HasAttribute(symbol, typeof(DependsOnAttribute).FullName!, null, false, out var args))
                    {
                        var types = ((IEnumerable<TypedConstant>)args[0]!).Select(c => (INamedTypeSymbol)c.Value!);
                        foreach (var type in types)
                        {
                            bool _dependsOnSelf = false;
                            SortedOutputBuild(root, type, stringBuilder, formatTabs, ref _dependsOnSelf);
                        }
                    }
                    //var dependentTypes = DependentTypes(symbol);
                    //if (dependentTypes.Contains(symbol, SymbolEqualityComparer.Default))
                    //{
                    //    //var metadata = global.GetMetadata(symbol.OriginalDefinition);
                    //    //if (metadata != null)
                    //    //{
                    //    if (global.ShouldExportType(symbol.OriginalDefinition, null) && stubbed.Add(symbol.OriginalDefinition))
                    //        stringBuilder.AppendLine($"        {Constants.AssemblyRegistryName}.{Constants.AssemblyTypeProxyName}(\"{symbol.OriginalDefinition.CreateSignature(global, withGlobalNamespace: false, withAssemblySlugNamespace: true)}\");");
                    //    //}
                    //}
                    IEnumerable<INamedTypeSymbol> GetDirectDependecies(INamedTypeSymbol symbol)
                    {
                        if (symbol.BaseType != null)
                        {
                            yield return symbol.BaseType;
                            foreach (var ss in symbol.BaseType.TypeArguments)
                            {
                                if (ss is INamedTypeSymbol nt)
                                {
                                    yield return nt;
                                    //foreach(var sss in GetDirectDependecies)
                                }
                            }
                            if (symbol.BaseType.ContainingType != null)
                            {
                                foreach (var ss in symbol.BaseType.ContainingType.TypeArguments)
                                {
                                    if (ss is INamedTypeSymbol nt)
                                    {
                                        yield return nt;
                                        //foreach(var sss in GetDirectDependecies)
                                    }
                                }
                            }
                        }
                        if (symbol.EnumUnderlyingType != null)
                        {
                            yield return symbol.EnumUnderlyingType;
                        }
                        foreach (var s in symbol.Interfaces)
                        {
                            yield return s;
                            foreach (var ss in s.TypeArguments)
                            {
                                if (ss is INamedTypeSymbol nt)
                                {
                                    yield return nt;
                                    //foreach(var sss in GetDirectDependecies(nt))
                                    //yield return sss;
                                }
                            }
                        }
                    }
                    var directDependency = GetDirectDependecies(symbol);
                    foreach (var dep in directDependency)
                    {
                        if (dep.ContainingAssembly.Equals(symbol.ContainingAssembly, SymbolEqualityComparer.Default) &&
                            dep.ContainingSymbol.Kind != SymbolKind.NamedType &&
                            !symbol.Equals(dep, SymbolEqualityComparer.Default) &&
                            !outputted.Contains(dep.OriginalDefinition))
                        {
                            //var metadata = global.GetMetadata(dep.OriginalDefinition);
                            //if (metadata != null)
                            //{
                            if (global.ShouldExportType(dep.OriginalDefinition, null) && stubbed.Add(dep.OriginalDefinition))
                            {
                                var typeMetadata = global.GetRequiredMetadata(dep.OriginalDefinition);// SyntaxSymbols.GetValueOrDefault(node)?.First() ?? default;
                                string fullClassName;
                                if (typeMetadata.OverloadName != null)
                                {
                                    if (dep.OriginalDefinition.Arity > 0)
                                    {
                                        fullClassName = typeMetadata.OverloadName.TrimEnd('$') + $"<{string.Join(",", Enumerable.Range(1, dep.Arity).Select(n => ""))}>";
                                    }
                                    else
                                    {
                                        fullClassName = typeMetadata.OverloadName;
                                    }
                                }
                                else
                                {
                                    fullClassName = typeMetadata.OverloadName!;
                                }
                                if (global.BuildFlags.HasFlag(NetJsBuildFlags.Global) && fullClassName.StartsWith(global.GlobalName + "."))
                                {
                                    fullClassName = fullClassName.Substring(global.GlobalName.Length + 1);
                                }
                                stringBuilder.AppendLine($"        {Constants.AssemblyRegistryName}.{Constants.AssemblyTypeProxyName}(\"{fullClassName}\", \"{dep.OriginalDefinition.CreateSignature(global, withGlobalNamespace: false, withAssemblySlugNamespace: true).RemoveGenericParameterNames(out _)}\");");
                            }
                            //}
                        }
                    }
                    //if (symbol.Arity > 0)
                    //{
                    //    foreach (var t in symbol.TypeArguments)
                    //    {
                    //        if (t is INamedTypeSymbol genericArgument)
                    //        {
                    //            if (genericArgument.OutputRank(0) > symbol.OutputRank(0) && !outputted.Contains(genericArgument.OriginalDefinition))
                    //            {
                    //                var metadata = global.GetMetadata(t);
                    //                if (metadata != null)
                    //                {
                    //                    if (stubbed.Add(genericArgument.OriginalDefinition))
                    //                        stringBuilder.AppendLine($"        {Constants.AssemblyRegistryName}.{Constants.AssemblyTypeProxyName}(\"{metadata.FullName}\");");
                    //                }
                    //            }
                    //            //if (!nt.IsGenericType && t.OriginalDefinition.Equals(root.OriginalDefinition, SymbolEqualityComparer.Default))
                    //            //{
                    //            //    if (!dependsOnSelf)
                    //            //    {
                    //            //        dependsOnSelf = true;
                    //            //        var metadata = global.GetMetadata(t);
                    //            //        if (metadata != null)
                    //            //        {
                    //            //            if (stubbed.Add(nt))
                    //            //                stringBuilder.AppendLine($"        {Constants.AssemblyRegistryName}.{Constants.AssemblyTypeProxyName}(\"{metadata.FullName}\");");
                    //            //        }
                    //            //    }
                    //            //}

                    //            //SortedOutputBuild(root, nt, stringBuilder, formatTabs, ref dependsOnSelf);
                    //        }
                    //    }
                    //}
                    ////bool isOutputted = outputted.Contains(symbol.OriginalDefinition);
                    ////if (isOutputted)
                    ////{
                    ////    return;
                    ////}
                    ////bool isOutputting = outputting.Contains(symbol.OriginalDefinition);
                    ////if (isOutputting) //this symbol has dependency on self
                    ////{
                    ////    var metadata = global.GetMetadata(symbol);
                    ////    if (metadata != null)
                    ////    {
                    ////        if (stubbed.Add(symbol))
                    ////            stringBuilder.AppendLine($"        {Constants.AssemblyRegistryName}.{Constants.AssemblyTypeProxyName}(\"{metadata.FullName}\");");
                    ////    }
                    ////    return;
                    ////}
                    ////outputting.Add(symbol.OriginalDefinition);
                    //if (symbol.BaseType != null)
                    //{
                    //    if (symbol.BaseType.Arity > 0)
                    //    {
                    //        foreach (var t in symbol.BaseType.TypeArguments)
                    //        {
                    //            if (t is INamedTypeSymbol genericArgument)
                    //            {
                    //                if (genericArgument.OutputRank(0) > symbol.OutputRank(0) && !outputted.Contains(genericArgument.OriginalDefinition))
                    //                {
                    //                    var metadata = global.GetMetadata(t.OriginalDefinition);
                    //                    if (metadata != null)
                    //                    {
                    //                        if (stubbed.Add(genericArgument.OriginalDefinition))
                    //                            stringBuilder.AppendLine($"        {Constants.AssemblyRegistryName}.{Constants.AssemblyTypeProxyName}(\"{metadata.FullName}\");");
                    //                    }
                    //                }
                    //            }
                    //        }
                    //    }
                    //    //bool mdependsOnSelf = false;
                    //    //SortedOutputBuild(symbol, symbol.BaseType, stringBuilder, formatTabs, ref mdependsOnSelf);
                    //}
                    //foreach (var i in symbol.AllInterfaces)
                    //{
                    //    if (i.Arity > 0)
                    //    {
                    //        foreach (var t in i.TypeArguments)
                    //        {
                    //            if (t is INamedTypeSymbol genericArgument)
                    //            {
                    //                if ((genericArgument.OutputRank(0) > symbol.OutputRank(0) || symbol.Equals(genericArgument, SymbolEqualityComparer.Default)) && !outputted.Contains(genericArgument.OriginalDefinition))
                    //                {
                    //                    var metadata = global.GetMetadata(t.OriginalDefinition);
                    //                    if (metadata != null)
                    //                    {
                    //                        if (stubbed.Add(genericArgument.OriginalDefinition))
                    //                            stringBuilder.AppendLine($"        {Constants.AssemblyRegistryName}.{Constants.AssemblyTypeProxyName}(\"{metadata.FullName}\");");
                    //                    }
                    //                }
                    //            }
                    //        }
                    //    }
                    //    //bool mdependsOnSelf = false;
                    //    //SortedOutputBuild(symbol, i, stringBuilder, formatTabs, ref mdependsOnSelf);
                    //}
                    //var visitor = global.TypeVisitors.GetValueOrDefault(symbol.OriginalDefinition);
                    //if (visitor != null)
                    //{
                    //    foreach (var dep in visitor.Dependencies)
                    //    {
                    //        SortedOutputBuild(root, dep, stringBuilder, formatTabs, ref dependsOnSelf);
                    //    }
                    //}
                    var writer = global.TypeWriters.GetValueOrDefault(symbol.OriginalDefinition);
                    if (writer != null)
                    {
                        var code = writer.Build(formatTabs);
                        if (!string.IsNullOrWhiteSpace(code))
                            stringBuilder.AppendLine(code);
                    }
                    outputted.Add(symbol.OriginalDefinition);
                }

                if (global.BuildFlags.HasFlag(NetJsBuildFlags.SingleFile))
                {
                    //var existingFolder = Path.Combine(output.OutputPath, Constants.OutputFolderName);
                    //if (Directory.Exists(existingFolder))
                    //Directory.Delete(existingFolder, true);
                    string bootCodes = "";
                    string codes;
                    if (global.BuildFlags.HasFlag(NetJsBuildFlags.Global))
                    {
                        StringBuilder stringBuilder = new();
                        StringBuilder bootStringBuilder = new();
                        foreach (var type in global.TypeVisitors.Where(e =>
                        {
                            return global.IsBootClass(e.Key);
                        }).SortTypesForJavaScript(e => e.Key)
                        //.OrderBy(o =>
                        //{
                        //    if (global.HasAttribute(o.Key, typeof(OutputOrderAttribute).FullName!, null, false, out var args))
                        //    {
                        //        int a = int.Parse(args[0]!.ToString()!);
                        //        return a;
                        //    }
                        //    return o.Key.OutputRank();
                        //    //return 0;
                        //})
                        //.ThenBy(e => e.Key.ComputeOutputTypeName(global))  //order in a predictable manner so we dont keep losing breakpoint position when debugging
                        )
                        {
                            var writer = global.TypeWriters.GetValueOrDefault(type.Key.OriginalDefinition);
                            if (writer != null)
                            {
                                //var writer = visitor.TypeWriters[type];
                                //foreach (var writer in visitor.TypeWriters.Values)
                                //{
                                var code = writer.Build(1);
                                if (!string.IsNullOrWhiteSpace(code))
                                    bootStringBuilder.AppendLine(code);
                                //}
                                outputted.Add(type.Key.OriginalDefinition);
                            }
                        }
                        List<KeyValuePair<INamedTypeSymbol, TranslatorSyntaxVisitor>> sorted = default!;
                        "Sorting classes".Profile(() =>
                        {
                            sorted = global.TypeVisitors.Where(e =>
                            {
                                return !global.IsBootClass(e.Key);
                                //return !global.HasAttribute(e, typeof(BootAttribute).FullName, null, false, out _);
                            })
                            .OrderBy(o =>
                            {
                                if (global.HasAttribute(o.Key, typeof(OutputOrderAttribute).FullName!, null, false, out var args))
                                {
                                    int a = int.Parse(args[0]!.ToString()!);
                                    return a;
                                }
                                if (isSystemPrivateCoreLib)
                                {
                                    if (o.Key.SpecialType != SpecialType.None)
                                    {
                                        return (int)o.Key.SpecialType;
                                    }
                                }
                                return o.Key.OutputRank();
                            })
                            .SortTypesForJavaScript(e => e.Key);
                        });
                        foreach (var tw in sorted
                        ////.OrderBy(e => e.Key.ComputeOutputTypeName(global))  //order in a predictable manner so we dont keep losing breakpoint position when debugging
                        //.OrderBy(o =>
                        //{
                        //    if (global.HasAttribute(o.Key, typeof(OutputOrderAttribute).FullName!, null, false, out var args))
                        //    {
                        //        int a = int.Parse(args[0]!.ToString()!);
                        //        return a;
                        //    }
                        //    return o.Key.OutputRank();
                        //})
                        )
                        {
                            bool dependsOnSelf = false;
                            SortedOutputBuild(tw.Key, tw.Key, stringBuilder, 2, ref dependsOnSelf);
                        }
                        bootCodes = bootStringBuilder.ToString().Trim();
                        codes = stringBuilder.ToString().Trim();
                    }
                    else
                    {
                        codes = string.Join("\r\n", global.Visitors.Select(v => v.Value.Build(2).Trim()).Where(e => !string.IsNullOrEmpty(e)));
                    }
                    //                if (global.ModuleInitializers.Count > 0)
                    //                {
                    //                    codes +=
                    //                        @$"
                    //        static {Constants.RunModuleInitializersName}()
                    //        {{
                    //{string.Join("\r\n", global.ModuleInitializers.Select(e => "            " + e))}
                    //        }}
                    //";
                    //                }
                    //var metadataBuilder = new ReflectionMetadataBuilder(global, isSystemPrivateCoreLib, contentFiles.Where(e => e.EndsWith(".resx")).ToArray(), embeddedFiles.ToArray());
                    var reflectionMetadata = metadataBuilder.FromAssemblySymbol(csCompilation.Assembly);
                    var refAssemblySlugs = string.Join(", ", csCompilation.SourceModule.ReferencedAssemblySymbols.Select(a => global.GetAssemblyGlobalSlug(a)));
                    var refAssemblyJoinedSlugs = string.Join(", ", csCompilation.SourceModule.ReferencedAssemblySymbols.Select(a => "\"" + a.Name + "\""));
                    var outputFileName = Constants.OutputFolderName + Path.DirectorySeparatorChar + _project.GetAssemblyName() + ".js";
                    var appDomain = isSystemPrivateCoreLib ? (INamedTypeSymbol)global.GetSymbol("System.AppDomain", null) : null;
                    var initDomain = isSystemPrivateCoreLib ? appDomain?.GetMembers("Initialize").Single() : null;
                    var initDomainMetadata = initDomain != null ? global.GetRequiredMetadata(initDomain) : null;
                    var createAssembly = isSystemPrivateCoreLib ? appDomain?.GetMembers("CreateAssembly").Single() : null;
                    var createAssemblyMetadata = createAssembly != null ? global.GetRequiredMetadata(createAssembly) : null;
                    //{ (isSystemPrivateCoreLib ? $"{global.GlobalName}.{Constants.AssemblyRegistryName} = {createAssemblyMetadata?.InvocationName}{global.GlobalName}.{global.GetAssemblyGlobalSlug(global.Compilation.Assembly)}.{(global.BuildFlags.HasFlag(NetJsBuildFlags.MinifyNamespaces) ? "S" : "System")}.AppDomain.{Constants.AssemblyRegistryName};" : "")}
                    //{ (isSystemPrivateCoreLib ? $"{global.GlobalName}.{global.GetAssemblyGlobalSlug(global.Compilation.Assembly)}.{(global.BuildFlags.HasFlag(NetJsBuildFlags.MinifyNamespaces) ? "S" : "System")}.AppDomain.{Constants.AppDomainInitialize}($asm)" : "")}
                    var trimming = global.Compilation.Assembly.TrimmableBoundary(global);
                    var jsCode = global.BuildFlags.HasFlag(NetJsBuildFlags.Global) ? @$"
{trimming.Start}
//Built on {DateTime.UtcNow}
(async function () {{
(function ($global, {global.GlobalName}{(refAssemblySlugs.Length > 0 ? ", " : "")}{refAssemblySlugs}) {{
    ""use strict"";
    let _;
{string.Join("\r\n", global.Visitors.Values.SelectMany(e => e.DefineGlobalVariables).Select(v => $"    let {v};"))}
    {(isSystemPrivateCoreLib ? "let $asm; function $setasm(v){ $asm = v; }" : "")}
    {bootCodes}
    {(isSystemPrivateCoreLib ? $"{global.GlobalName}.{Constants.AssemblyRegistryName} = {createAssemblyMetadata?.InvocationName};" : "")}
	{global.GlobalName}.{Constants.AssemblyRegistryName}(
    ""{_project.GetAssemblyName()}"", 
    {JsonSerializer.Serialize(reflectionMetadata, ReflectionMetadataBuilder.SerializationOption)},
    function({Constants.AssemblyRegistryName})
	{{
        {(isSystemPrivateCoreLib ? "$setasm($asm);" : "")}
        {(isSystemPrivateCoreLib ? $"{initDomainMetadata?.InvocationName}($asm)" : "")}
        {codes}
	}});
}})(window, window.{Constants.ProjectName}.{Constants.BootName}(), ...await window.{Constants.ProjectName}.$require({refAssemblyJoinedSlugs}));
}})();
{trimming.End}
" : codes;
                    var stream = StringToStream(jsCode);
                    pendingTask.Add(_output.Output(global, outputFileName, stream));
                    sortedOutputtedJsFiles.Add(outputFileName);
                    packages.Add((outputFileName, stream));
                    if (global.BuildFlags.HasFlag(NetJsBuildFlags.MinifyJs))
                    {
                        "Minifying JS".Profile(() =>
                        {
                            try
                            {
                                var minified = NUglify.Uglify.Js(jsCode, new NUglify.JavaScript.CodeSettings
                                {
                                    IgnoreErrorList = "JS1306"
                                });
                                //if (!minified.HasErrors)
                                {
                                    var laxEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
                                    byte[] fileBytes = laxEncoding.GetBytes(minified.Code);
                                    var uglyStream = new MemoryStream(fileBytes);
                                    var uglyFileName = Path.ChangeExtension(outputFileName, ".min.js");
                                    pendingTask.Add(_output.Output(global, uglyFileName, uglyStream));
                                    //sortedOutputtedJsFiles.Add(uglyFileName);
                                    packages.Add((uglyFileName, uglyStream));
#if DEBUG
                                    //minified.Code.TokenHistogram();
#endif
                                }
                            }
                            catch { }
                        });
                    }
                }
                else
                {
                    var existingFile = Path.Combine(_output.OutputPath, "js", Path.ChangeExtension(_project.GetAssemblyName(), ".js"));
                    if (File.Exists(existingFile))
                        File.Delete(existingFile);
                    foreach (var visitor in global.Visitors)
                    {
                        var codes = visitor.Value.Build(2).Trim();
                        if (!string.IsNullOrEmpty(codes))
                        {
                            var relative = Path.GetRelativePath(_project.DirectoryPath, visitor.Key.FilePath);
                            var filePath = (_project.DirectoryPath.Split('\\', '/').LastOrDefault() ?? "") + Path.ChangeExtension(relative, "js");
                            pendingTask.Add(_output.Output(global, filePath, StringToStream(global.BuildFlags.HasFlag(NetJsBuildFlags.Global) ? @$"
(function ({global.GlobalName}, $global) {{
    ""use strict"";
    let _;
	{global.GlobalName}.{Constants.AssemblyRegistryName}(""{_project.GetAssemblyName()}"", function({Constants.AssemblyRegistryName})
	{{
        {codes}
	}});
}})(window.{Constants.ProjectName}.{Constants.BootName}(), window)" : codes)));
                            //var path = Path.Combine(outputPath, "js", filePath);
                            ////var path = Path.Combine(outputPath, "js", $"{Path.ChangeExtension(Path.GetFileName(visitor.Key.FilePath), "js")}");
                            //var dir = Path.GetDirectoryName(path);
                            //if (dir != null && !Directory.Exists(dir))
                            //    Directory.CreateDirectory(dir);
                            //File.WriteAllText(Path.Combine(outputPath, path), visitor.Value.ToString());
                            //outputtedFiles.Add(filePath);
                        }
                    }
                }
            });
        }

        void WriteOwnSymbolToDisk()
        {
            "Write symbol to disk".Profile(() =>
            {
                var yaml = serializer!.Serialize(global.Symbols);
                var yamlFileName = _project.GetAssemblyName() + $".Symbols.yaml";
                var yamlStream = StringToStream(yaml);
                pendingTask.Add(_output.Output(global, yamlFileName, yamlStream));
                packages.Add((yamlFileName, yamlStream));
            });
        }

        void WriteIndexHtml(bool fromTrimming = false, bool minified = false, IEnumerable<string>? outputJsFiles = null)
        {
            if (global.MainEntry != null)
            {
                $"Write index{(fromTrimming ? ".trimmed" : "")}{(minified ? ".min" : "")}.html to disk".Profile(() =>
                {
                    var lazyLoad = _project.Evaluate("BlazorWebAssemblyLazyLoad", true);
                    var meta = global.GetRequiredMetadata(global.MainEntry);

                    var jss = (outputJsFiles ?? sortedOutputtedJsFiles)
                        .Where(o => indexFile == null || !o.EndsWith("blazor.netjs.js"))//dont add blazor file again to index.html, already there
                        .Where(o =>
                        {
                            var name = Path.GetFileNameWithoutExtension(Path.GetFileName(o));
                            return !lazyLoad.Any(lz =>
                            {
                                var sname = name.AsSpan();
                                if (sname.StartsWith(Constants.ProjectName + "."))
                                {
                                    sname = sname[(Constants.ProjectName.Length + 1)..];
                                }
                                return sname.SequenceEqual(Path.GetFileNameWithoutExtension(lz));
                            });
                        })
                        .Where(o => o.StartsWith(Constants.OutputFolderName) && o.EndsWith(".js"))
                        .Select(o =>
                        {
                            var ret = o.Replace(Constants.OutputFolderName + "/", "").Replace(Constants.OutputFolderName + "\\", "");
                            if (ret.StartsWith("NetJs.") && ret != "NetJs.Boot.js")
                            {
                                if (fromTrimming)
                                {
                                    ret = Path.ChangeExtension(ret, minified ? ".trimmed.min.js" : ".trimmed.js");
                                }
                                else
                                {
                                    if (minified)
                                        ret = Path.ChangeExtension(ret, ".min.js");
                                }
                            }
                            return ret;
                        })
                        .Distinct()
                        .ToArray();
                    var switches = string.Join("\r\n            ", _project.GetSwitches().Select(s => $"{global.GlobalName}.{Constants.SetSwitch}(\"{s.Key}\", {(s.Value ? "true" : "false")});"));
                    bool hasBlazorNet = jss.Any(o => o.EndsWith("blazor.netjs.js"));
                    var insertHead = @$"
    {(string.Join("\r\n    ", jss.Select(o => $"<script type=\"text/javascript\" src=\"{Path.GetFileName(o)}\"{(o.EndsWith("blazor.netjs.js") ? " autostart=\"false\"" : "")}></script>")))}
";
                    var insertScripts = @$"
	<script type=""{(global.BuildFlags.HasFlag(NetJsBuildFlags.Global) ? "text/javascript" : "module")}"">
        ({(global.MainEntry.IsAsync ? "async " : "")}function ({global.GlobalName}, $global) {{
            ""use strict"";
            {(fromTrimming ? $"window.{Constants.ProjectName}.$trimmed = true;" : "")}
            {(minified ? $"window.{Constants.ProjectName}.$minified = true;" : "")}
            {switches}
            {(hasBlazorNet && indexFile == null ? "Blazor.start();" : "")}
            {StreamToString(_output.HtmlScriptContent)}
            {(!global.BuildFlags.HasFlag(NetJsBuildFlags.Global) ? $"import {global.MainEntry.ContainingSymbol.Name} from \"/{Path.GetFileNameWithoutExtension(global.MainEntry.DeclaringSyntaxReferences.First().SyntaxTree.FilePath)}.js\"" : "")}
            {(!global.BuildFlags.HasFlag(NetJsBuildFlags.Global) ? $"{global.MainEntry.ContainingSymbol.Name}.Main();" : "")}
            {(global.BuildFlags.HasFlag(NetJsBuildFlags.Global) ? $"{(global.MainEntry.IsAsync ? "await " : "")}{meta.InvocationName}();" : "")}
        }})(window.{Constants.ProjectName}.{Constants.BootName}(), window)
	</script>
";
                    if (indexFile != null)
                    {
                        var text = File.ReadAllText(indexFile);
                        text = text.Replace("</head>", insertHead + "\r\n</head>")
                            .Replace("</body>", insertScripts + "\r\n</body>")
                            .Replace("_framework/blazor.webassembly#[.{fingerprint}].js", "_framework/blazor.netjs.js")
                            .Replace("_framework/blazor.webassembly.js", "_framework/blazor.netjs.js");
                        var relativePath = Path.GetRelativePath(_project.GetFolder(), fromTrimming ? Path.ChangeExtension(indexFile, minified ? ".trimmed.min.html" : ".trimmed.html") : (minified ? Path.ChangeExtension(indexFile, ".min.html") : indexFile));
                        pendingTask.Add(_output.Output(global,
                            !relativePath.StartsWith(Constants.OutputFolderName + Path.DirectorySeparatorChar) ? Constants.OutputFolderName + Path.DirectorySeparatorChar + relativePath : relativePath,
                            new MemoryStream(Encoding.UTF8.GetBytes(text))));
                    }
                    else
                    {
                        var index = $@"
<!DOCTYPE html>
<html lang=""en"">
<head>
    <meta charset=""UTF-8"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <title>{_project.Evaluate("AppicationTitle").LastOrDefault()}</title>
    <style>
        {StreamToString(_output.HtmlStyleContent)}
    </style>
{insertHead}
</head>
<body>
    <app id=""app""></app>
        {StreamToString(_output.HtmlBodyContent)}
{insertScripts}
</body>
</html>
";
                        pendingTask.Add(_output.Output(global, Constants.OutputFolderName + Path.DirectorySeparatorChar + (fromTrimming ? (minified ? "index.trimmed.min.html" : "index.trimmed.html") : (minified ? "index.min.html" : "index.html")), StringToStream(index)));
                    }
                });
            }
        }

        async Task TrimAssemblies()
        {
            if (global.MainEntry != null && (global.BuildFlags.HasFlag(NetJsBuildFlags.TrimAssemblies) || _project.Evaluate("TrimAssemblies").FirstOrDefault() == "true"))
            {
                await "Trimming".ProfileAsync(async () =>
                {
                    var trimmer = new StaticAnalysisMarkAndSweepTrimmer(global);
                    List<string> outputs = new();
                    await trimmer.RunTrimming(_output, sortedOutputtedJsFiles, trimTraces: ["TRACE", "DEBUG"], outputAssemblyFiles: outputs);
                    WriteIndexHtml(true, false, outputJsFiles: outputs);
                    if (global.BuildFlags.HasFlag(NetJsBuildFlags.MinifyJs))
                        WriteIndexHtml(true, true, outputJsFiles: outputs);
                });
            }
        }

        void WritePackages()
        {
            "Write package".Profile(() =>
            {
                var targetFramework = _project.GetBaseTargetFramework();
                //if (targetFramework == "netstandard2.0" || targetFramework == "netstandard2.1")
                //{
                //    targetFramework = _defaultTargetFramework;
                //}
                if (!targetFramework.EndsWith("-browser"))
                {
                    targetFramework += "-browser";
                }
                var localPackageCacheFolder = $"{metadataProvider.LocalPackageCacheFolder}{Path.DirectorySeparatorChar}{targetFramework}{Path.DirectorySeparatorChar}{_project.GetAssemblyName()}";
                if (Directory.Exists(localPackageCacheFolder))
                    Directory.Delete(localPackageCacheFolder, true);
                Directory.CreateDirectory(localPackageCacheFolder);

                using (var fileStream = new MemoryStream())
                {
                    using (var zipArchive = new ZipArchive(fileStream, ZipArchiveMode.Create, leaveOpen: true))
                    {
                        foreach (var kv in packages)
                        {
                            var sourceName = kv.IsT0 ? kv.AsT0.Item1 : kv.AsT1.Item1;
                            using (var sourceStream = kv.IsT0 ? new FileStream(kv.AsT0.Item2, FileMode.Open, FileAccess.Read, FileShare.Read) : kv.AsT1.Item2)
                            {
                                sourceStream.Position = 0;

                                var path = $"{localPackageCacheFolder}{Path.DirectorySeparatorChar}{sourceName}";
                                var dir = Path.GetDirectoryName(path)!;
                                if (!Directory.Exists(dir))
                                    Directory.CreateDirectory(dir);

                                using (var fs = new FileStream(path, FileMode.Create))
                                {
                                    sourceStream.CopyTo(fs);
                                }

                                sourceStream.Position = 0;
                                var zipEntry = zipArchive.CreateEntry(sourceName.Replace("\\", "/")); //Without replace, we have issue on MacOs when extracting the archive as path slash \ is interpreted as a valid file char
                                using (var zipEntryStream = zipEntry.Open())
                                    sourceStream.CopyTo(zipEntryStream);
                            }
                        }
                    }
                    var zipPackageFolder = _project.Evaluate("ZipPackageFolder").LastOrDefault() ?? _config.OutputPackageSink;
                    if (!string.IsNullOrEmpty(zipPackageFolder))
                    {
                        if (!Directory.Exists(zipPackageFolder))
                            Directory.CreateDirectory(zipPackageFolder);
                        var path = $"{zipPackageFolder}{Path.DirectorySeparatorChar}{targetFramework}{Path.DirectorySeparatorChar}{_project.GetAssemblyName()}.package.zip";
                        var folder = Path.GetDirectoryName(path)!;
                        if (!Directory.Exists(folder))
                            Directory.CreateDirectory(folder);
                        fileStream.Position = 0;
                        using (var fs = new FileStream(path, FileMode.Create))
                        {
                            fileStream.CopyTo(fs);
                        }
                    }
                }
            });
        }

        public string? Error { get; set; }
        public async Task<bool> Build()
        {
            metadataProvider = new MetadataProvider(_config, _dotnetPath, _dotnetVersion, _dotnetSdkPath, _dotnetSdkVersion, _defaultTargetFramework, _datFolder, _tempFolder, deSerializer);
            if (!Directory.Exists(_output.OutputPath))
                Directory.CreateDirectory(_output.OutputPath);

            Clean();

            await BuildRazorFiles();

            await PreBuildSyntaxTree();

            await RewiteFirstPass();

            await RewiteSecondPass();

            RunResXGenerator();

            await ReBuildSyntaxTree();

            RunSourceGenerators();

            if (!EmitDll())
                return false;

            PrepareToTranspile();

            Transpile();

            WriteOwnMetadataToDisk();

            CopyDependencies();

            CopyOwnAssets();

            WriteTranslatedJsToDisk();

            WriteOwnSymbolToDisk();

            WriteIndexHtml(false, false);
            if (global.BuildFlags.HasFlag(NetJsBuildFlags.MinifyJs))
                WriteIndexHtml(false, true);

            await TrimAssemblies();

            WritePackages();

            await Task.WhenAll(pendingTask);

            return true;
        }
    }
}
