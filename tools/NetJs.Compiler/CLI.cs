using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NetJs.Compiler
{
    public static class CLIExtension
    {
        public static async Task<(int ExitCode, string StdOut)> CLI(
            this string command,
            string? workingDirectory = null,
            Action<string>? onOutput = null,
            Action<string>? onError = null,
            bool runDirect = false)
        {
            var startInfo = new ProcessStartInfo
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory=workingDirectory
            };

            // Strip MSBuildLocator / Visual Studio host environment variables inherited from NetJs
            foreach (var key in startInfo.Environment.Keys.Where(k =>
                k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) ||
                k.StartsWith("DOTNET_HOST", StringComparison.OrdinalIgnoreCase) ||
                k.Equals("DOTNET_ROOT", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                startInfo.Environment.Remove(key);
            }

            if (OperatingSystem.IsWindows())
            {
                startInfo.FileName = "cmd.exe";
                startInfo.Arguments = "/c " + command;
            }
            else if (OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())
            {
                startInfo.FileName = "/bin/sh";
                startInfo.Arguments = $"-c \"{command.Replace("\"", "\\\"")}\"";
            }
            else
            {
                throw new PlatformNotSupportedException("Unsupported operating system.");
            }

            using var process = new Process { StartInfo = startInfo };
            var stdOutBuilder = new StringBuilder();
            var stdErrBuilder = new StringBuilder();

            // Hook up real-time event handlers
            process.OutputDataReceived += (sender, e) =>
            {
                if (e.Data is not null)
                {
                    stdOutBuilder.AppendLine(e.Data);
                    onOutput?.Invoke(e.Data);
                }
            };

            process.ErrorDataReceived += (sender, e) =>
            {
                if (e.Data is not null)
                {
                    stdErrBuilder.AppendLine(e.Data);
                    (onError ?? onOutput)?.Invoke(e.Data); // Stream stderr to callback too
                }
            };

            process.Start();

            // Begin asynchronous reading on both streams
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            // Wait asynchronously without blocking a thread pool thread
            await process.WaitForExitAsync();

            var response = stdOutBuilder.ToString().TrimEnd();
            var errorResponse = stdErrBuilder.ToString().TrimEnd();

            if (process.ExitCode != 0 && !string.IsNullOrEmpty(errorResponse))
            {
                response = $"{response}\nError: {errorResponse}".Trim();
            }

            return (process.ExitCode, response);
        }

    }
}
