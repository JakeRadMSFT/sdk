// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.CommandLine;
using Microsoft.DotNet.Cli.Extensions;
using Microsoft.DotNet.Cli.Utils;

namespace Microsoft.DotNet.Cli.Commands.Tool.Execute;

/// <summary>
/// Maps well-known <c>dotnet &lt;command&gt;</c> invocations to one-shot tool packages so they run like
/// <c>dnx &lt;package&gt;</c> when no installed tool or PATH command provides the command.
/// </summary>
internal static class ToolCommandAliases
{
    internal const string InternalToolingSource = "https://devdiv.pkgs.visualstudio.com/_packaging/dotnet-core-internal-tooling/nuget/v3/index.json";

    internal static string? GetPackageId(string? commandName) => commandName switch
    {
        "buildx" => "Microsoft.DotNet.BuildX",
        "testx" => "Microsoft.DotNet.TestX",
        _ => null,
    };

    /// <summary>
    /// Built-in commands that can be redirected to another command through an environment variable,
    /// e.g. <c>DOTNET_CLI_BUILD_COMMAND=buildx</c> makes <c>dotnet build</c> run <c>dotnet buildx</c>.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> RedirectEnvironmentVariables = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["build"] = "DOTNET_CLI_BUILD_COMMAND",
        ["test"] = "DOTNET_CLI_TEST_COMMAND",
    };

    /// <summary>
    /// Applies <see cref="TryRedirectBuiltInCommand"/> from the process environment. Shared by the managed and
    /// NativeAOT entry points, which must reparse <paramref name="args"/> when this returns <see langword="true"/>.
    /// </summary>
    internal static bool TryApplyBuiltInCommandRedirect(ParseResult parseResult, ref string[] args)
    {
        if (TryRedirectBuiltInCommand(parseResult, args, Env.GetEnvironmentVariable, out string? environmentVariable) is not { } redirectedArgs)
        {
            return false;
        }

        Reporter.Verbose.WriteLine($"Redirecting 'dotnet {parseResult.RootSubCommandResult()}' to 'dotnet {string.Join(' ', redirectedArgs)}' because {environmentVariable} is set.");
        // Clear the variable so the target tool's own 'dotnet build'/'dotnet test' calls run the built-in command.
        Environment.SetEnvironmentVariable(environmentVariable!, null);
        args = redirectedArgs;
        return true;
    }

    /// <summary>
    /// Replaces a redirectable built-in command (see <see cref="RedirectEnvironmentVariables"/>) with the
    /// command named by its environment variable, keeping every other argument.
    /// </summary>
    /// <param name="environmentVariable">The variable that requested the redirect, so the caller can clear it
    /// and keep the target tool's own <c>dotnet build</c>/<c>dotnet test</c> calls from redirecting again.</param>
    /// <returns>The rewritten arguments, or <see langword="null"/> when no redirect applies.</returns>
    internal static string[]? TryRedirectBuiltInCommand(ParseResult parseResult, string[] args, Func<string, string?> getEnvironmentVariable, out string? environmentVariable)
    {
        environmentVariable = null;
        string command = parseResult.RootSubCommandResult();
        if (!RedirectEnvironmentVariables.TryGetValue(command, out string? variable)
            || getEnvironmentVariable(variable)?.Trim() is not { Length: > 0 } target
            || target == command)
        {
            return null;
        }

        int commandIndex = Array.IndexOf(args, command);
        if (commandIndex < 0)
        {
            return null;
        }

        environmentVariable = variable;
        string[] redirected = (string[])args.Clone();
        redirected[commandIndex] = target;
        return redirected;
    }

    /// <summary>
    /// Reparses an aliased command as <c>dotnet tool exec &lt;package&gt; --prerelease --source &lt;feed&gt; -- &lt;args&gt;</c>.
    /// </summary>
    /// <returns>The reparsed invocation, or <see langword="null"/> when the command is not aliased.</returns>
    internal static ParseResult? TryParseAsToolExecute(ParseResult parseResult, string[] args)
    {
        if (GetPackageId(parseResult.GetValue(Parser.RootCommand.DotnetSubCommand)) is not { } packageId)
        {
            return null;
        }

        return Parser.Parse(["tool", "exec", packageId, "--prerelease", "--source", InternalToolingSource, "--", .. args.GetSubArguments()]);
    }
}
