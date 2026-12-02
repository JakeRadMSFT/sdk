// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.CommandLine;
using Microsoft.DotNet.Cli.Extensions;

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
