// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.CommandLine;
using Microsoft.DotNet.Cli.Extensions;
using Microsoft.DotNet.Cli.Telemetry;
using Microsoft.DotNet.Cli.Utils;

namespace Microsoft.DotNet.Cli.Commands.Tool.Execute;

/// <summary>
/// Maps well-known <c>dotnet &lt;command&gt;</c> invocations to one-shot tool packages so they run like
/// <c>dnx &lt;package&gt;</c> when no installed tool or PATH command provides the command.
/// </summary>
internal static class ToolCommandAliases
{
    internal const string RedirectEnvironmentVariable = "DOTNET_CLI_USE_BUILDX_TESTX";

    internal static bool IsRedirectEnabled
    {
        get
        {
            string? value = Env.GetEnvironmentVariable(RedirectEnvironmentVariable);
            return GetRedirectEnabled(
                value,
                value is null && new LLMEnvironmentDetectorForTelemetry().IsLLMEnvironment());
        }
    }

    internal static bool GetRedirectEnabled(string? value, bool isAgentEnvironment) =>
        value is null
            ? isAgentEnvironment
            : EnvironmentVariableParser.ParseBool(value, defaultValue: false);

    internal static string? GetPackageId(string? commandName) => commandName switch
    {
        "buildx" => "Microsoft.DotNet.BuildX",
        "testx" => "Microsoft.DotNet.TestX",
        _ => null,
    };

    /// <summary>
    /// Applies <see cref="TryRedirectBuiltInCommand"/> in the managed CLI. The caller must reparse
    /// <paramref name="args"/> when this returns <see langword="true"/>.
    /// </summary>
    internal static bool TryApplyBuiltInCommandRedirect(ParseResult parseResult, ref string[] args)
    {
        if (TryRedirectBuiltInCommand(parseResult, args, IsRedirectEnabled) is not { } redirectedArgs)
        {
            return false;
        }

        string command = parseResult.RootSubCommandResult();
        Reporter.Verbose.WriteLine(
            $"Redirecting 'dotnet {command}' to 'dotnet {GetRedirectTarget(command)}' because {RedirectEnvironmentVariable} is enabled or an LLM environment was detected.");
        DisableBuiltInCommandRedirectForChild();
        args = redirectedArgs;
        return true;
    }

    internal static bool ShouldHandleRedirectInManaged(ParseResult parseResult) =>
        IsRedirectEnabled && (GetRedirectTarget(parseResult.RootSubCommandResult()) is not null || IsPackageAlias(parseResult));

    internal static bool IsPackageAlias(ParseResult parseResult) =>
        GetPackageId(parseResult.GetValue(Parser.RootCommand.DotnetSubCommand)) is not null;

    // Both tools can spawn a built-in build or test. Explicitly opt their child SDK processes out,
    // since an unset switch opts agent environments in.
    internal static void DisableBuiltInCommandRedirectForChild() =>
        Environment.SetEnvironmentVariable(RedirectEnvironmentVariable, "0");

    /// <summary>
    /// Replaces a redirectable built-in command with its tool alias, keeping every other argument.
    /// </summary>
    internal static string[]? TryRedirectBuiltInCommand(ParseResult parseResult, string[] args, bool enabled)
    {
        string command = parseResult.RootSubCommandResult();
        if (!enabled || GetRedirectTarget(command) is not { } target)
        {
            return null;
        }

        int commandIndex = Array.IndexOf(args, command);
        if (commandIndex < 0)
        {
            return null;
        }

        string[] redirected = (string[])args.Clone();
        redirected[commandIndex] = target;
        return redirected;
    }

    private static string? GetRedirectTarget(string command) => command switch
    {
        "build" => "buildx",
        "test" => "testx",
        _ => null,
    };

    /// <summary>
    /// Reparses an aliased command as <c>dotnet tool exec &lt;package&gt; --prerelease -- &lt;args&gt;</c>,
    /// using the standard NuGet configuration.
    /// </summary>
    /// <returns>The reparsed invocation, or <see langword="null"/> when the command is not aliased.</returns>
    internal static ParseResult? TryParseAsToolExecute(ParseResult parseResult, string[] args)
    {
        if (GetPackageId(parseResult.GetValue(Parser.RootCommand.DotnetSubCommand)) is not { } packageId)
        {
            return null;
        }

        return Parser.Parse(["tool", "exec", packageId, "--prerelease", "--", .. args.GetSubArguments()]);
    }
}
