using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.Extensions.Options;
using NetJs;
using NetJs.Compiler;
using NetJs.Translator;
using NetJs.Translator.CSharpToJavascript;
using Org.BouncyCastle.Utilities.Encoders;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.CommandLine;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Net.WebSockets;
using System.Reflection.Metadata;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.Tasks.Dataflow;
using System.Xml.Linq;
using TextCopy;
using YamlDotNet.Core.Tokens;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using CodeAnalysisProject = Microsoft.CodeAnalysis.Project;
using MsBuildProject = Microsoft.Build.Evaluation.Project;

record class ForEachProjectBuildContext
{
    public required string CsProjectFile { get; set; }
    public required string ProjectFolder { get; set; }
    public required SemaphoreSlim MaxParallelBuild { get; set; }
    public required Dictionary<string, string> BuildProperties { get; set; }
    public required MSBuildWorkspace Workspace { get; set; }
    public required ProjectCollection ProjectCollection { get; set; }
    public required MsBuildProject MsBuildProject { get; set; }
    public required CodeAnalysisProject CodeAnalysisProject { get; set; }
    public required TextWriter LogDestination { get; set; }
    public required ProjectWrapper Project { get; set; }
    public Exception? Result { get; set; }
}
