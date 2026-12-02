// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.CommandLine;
using Microsoft.DotNet.Cli.Extensions;
using Microsoft.DotNet.Cli.Telemetry;
using Microsoft.DotNet.Cli.Utils;
using Microsoft.DotNet.Cli.Utils.Extensions;

namespace Microsoft.DotNet.Cli.Commands.Tool.Execute;

/// <summary>
/// Maps well-known <c>dotnet &lt;command&gt;</c> invocations to one-shot tool packages so they run like
/// <c>dnx &lt;package&gt;</c> when no installed tool or PATH command provides the command.
/// </summary>
internal static class ToolCommandAliases
{
    internal const string RedirectEnvironmentVariable = "DOTNET_CLI_USE_BUILDX_TESTX";

    internal const string AutoRedirectValue = "auto";

    // The original built-in invocation, kept so a redirect can fall back if the tool can't be acquired.
    private static (string Command, string[] Args)? s_redirectedBuiltInCommand;

    /// <summary>
    /// Off unless opted in: a true value always enables the redirect, and <c>auto</c> enables it only
    /// when an agent environment is detected.
    /// </summary>
    internal static bool IsRedirectEnabled
    {
        get
        {
            string? value = Env.GetEnvironmentVariable(RedirectEnvironmentVariable);
            return string.Equals(value?.Trim(), AutoRedirectValue, StringComparison.OrdinalIgnoreCase)
                ? new LLMEnvironmentDetectorForTelemetry().IsLLMEnvironment()
                : EnvironmentVariableParser.ParseBool(value, defaultValue: false);
        }
    }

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
        Reporter.Verbose.WriteLine($"Redirecting 'dotnet {command}' to 'dotnet {GetRedirectTarget(command)}' because {RedirectEnvironmentVariable} is enabled (value: '{Env.GetEnvironmentVariable(RedirectEnvironmentVariable)}').");
        DisableBuiltInCommandRedirectForChild();
        s_redirectedBuiltInCommand = (command, args);
        args = redirectedArgs;
        return true;
    }

    internal static bool CanFallBackToBuiltInCommand => s_redirectedBuiltInCommand is not null;

    /// <summary>
    /// Runs the original built-in command after the redirect target could not be acquired, telling the
    /// caller (often an agent) why the redirect exists and how to restore it.
    /// </summary>
    internal static int FallBackToBuiltInCommand(Exception error, CancellationToken cancellationToken)
    {
        var (command, args) = s_redirectedBuiltInCommand!.Value;
        s_redirectedBuiltInCommand = null;
        string target = GetRedirectTarget(command)!;
        string packageId = GetPackageId(target)!;
        string reason = error.Message.Split('\n', 2)[0].Trim();

        Reporter.Error.WriteLine($"""
            warning: Could not acquire the '{packageId}' tool, so 'dotnet {command}' is running the built-in command instead.
              Why: {RedirectEnvironmentVariable}={Env.GetEnvironmentVariable(RedirectEnvironmentVariable)} routes 'dotnet {command}' to 'dotnet {target}', which skips up-to-date projects and reuses a warm build server to make repeated builds faster.
              Cause: {reason}
              To fix, do one of the following:
                - Add a NuGet feed that contains '{packageId}' to the NuGet.Config used by this directory (sign in if the feed requires authentication).
                - Install the tool: dotnet tool install --global {packageId} --prerelease
                - Set {RedirectEnvironmentVariable}=0 to always use the built-in 'dotnet {command}'.
            """.Yellow());

        return CommandInvocation.ExecuteInternalCommand(Parser.Parse(args), cancellationToken);
    }

    internal static bool ShouldHandleRedirectInManaged(ParseResult parseResult) =>
        IsRedirectEnabled && (GetRedirectTarget(parseResult.RootSubCommandResult()) is not null || IsPackageAlias(parseResult));

    internal static bool IsPackageAlias(ParseResult parseResult) =>
        GetPackageId(parseResult.GetValue(Parser.RootCommand.DotnetSubCommand)) is not null;

    // Both tools can spawn a built-in build or test. Keep their child SDK processes opted out,
    // regardless of the parent setting.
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

        // Use the parsed tokens so response files are expanded; the tool does not understand @file.
        string[] redirected = [.. parseResult.Tokens.Select(t => t.Value)];
        int commandIndex = Array.IndexOf(redirected, command);
        if (commandIndex < 0)
        {
            return null;
        }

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
