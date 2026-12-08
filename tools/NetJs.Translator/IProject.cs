using LivingThing.Core.Frameworks.Common.OneOf;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NetJs.Translator.CSharpToJavascript;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NetJs.Translator
{
    public interface IProject
    {
        CSharpCompilation? Compilation { get; }
        CompilationOptions? CompilationOptions { get; }
        string DirectoryPath { get; }
        string FullPath { get; }
        string SDK { get; }
        string BaseIntermediateOutputPath { get; }
        string IntermediateOutputPath { get; }
        IEnumerable<string> Evaluate(string propertyName, bool allItems = false);
        string GetAssemblyName();
        string GetRootNamespace();
        string GetOutputPath();
        string GetPackageFramework();
        void UpgradeTargetFramework(string newTargetFramework);
        string GetBaseTargetFramework();
        string GetTargetFramework();
        string GetPlatform();
        string GetConfiguration();
        NetJsBuildFlags GetBuildFlags();
        IList<string> GetSourceFiles();
        IList<string> GetContentFiles();
        IList<string> GetLinkerFiles();
        IList<string> GetEmbeddedFiles();
        IList<string> GetGlobalUsings();
        bool? GetSwitch(string name);
        Dictionary<string, bool> GetSwitches();
        Task<IProject?> LoadDependency(string? projectName, string? packageName);
        bool Build();
    }

    public interface IProjectOutputProvider
    {
        string OutputPath { get; }
        Stream HtmlScriptContent { get; }
        Stream HtmlStyleContent { get; }
        Stream HtmlBodyContent { get; }
        IEnumerable<string> OutputtedFiles { get; }
        Task Output(GlobalCompilationVisitor global, string destinationRelativePath, OneOf<string, Stream> content);
    }
}
