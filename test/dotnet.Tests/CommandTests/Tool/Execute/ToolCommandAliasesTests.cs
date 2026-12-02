// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.DotNet.Cli.Commands.Tool.Execute;
using Parser = Microsoft.DotNet.Cli.Parser;

namespace Microsoft.DotNet.Tests.ParserTests
{
    [TestClass]
    public class ToolCommandAliasesTests : SdkTest
    {
        [TestMethod]
        [DataRow("buildx", "Microsoft.DotNet.BuildX")]
        [DataRow("testx", "Microsoft.DotNet.TestX")]
        public void AliasedCommandParsesAsPrereleaseToolExecuteWithoutSourceOverride(string command, string expectedPackageId)
        {
            string[] args = [command, "App.csproj", "--no-server", "--", "--filter", "Name=A"];

            var result = ToolCommandAliases.TryParseAsToolExecute(Parser.Parse(args), args);

            result.Should().NotBeNull();
            result!.Errors.Should().BeEmpty();
            var definition = Assert.IsExactInstanceOfType<ToolExecuteCommandDefinition>(result.CommandResult.Command);
            result.GetValue(definition.PackageIdentityArgument).Id.Should().Be(expectedPackageId);
            result.GetValue(definition.PrereleaseOption).Should().BeTrue();
            result.GetValue(definition.SourceOption).Should().BeNullOrEmpty();
            result.GetValue(definition.CommandArgument).Should().Equal("App.csproj", "--no-server", "--", "--filter", "Name=A");
        }

        [TestMethod]
        [DataRow("build")]
        [DataRow("BuildX")]
        [DataRow("unknowntool")]
        public void NonAliasedCommandIsNotReparsed(string command)
        {
            string[] args = [command];

            ToolCommandAliases.TryParseAsToolExecute(Parser.Parse(args), args).Should().BeNull();
        }

        [TestMethod]
        [DataRow("build", "buildx")]
        [DataRow("test", "testx")]
        public void BuiltInCommandRedirectsWhenEnabled(string command, string target)
        {
            string[] args = ["-d", command, "App.csproj", "-c", "Release", "--", command];

            var redirected = ToolCommandAliases.TryRedirectBuiltInCommand(Parser.Parse(args), args, enabled: true);

            redirected.Should().Equal("-d", target, "App.csproj", "-c", "Release", "--", command);
        }

        [TestMethod]
        [DataRow("build", false)]
        [DataRow("test", false)]
        [DataRow("publish", true)]
        public void BuiltInCommandIsNotRedirected(string command, bool enabled)
        {
            string[] args = [command];

            ToolCommandAliases.TryRedirectBuiltInCommand(Parser.Parse(args), args, enabled).Should().BeNull();
        }

        [TestMethod]
        [DataRow("1", false, true)]
        [DataRow("true", false, true)]
        [DataRow("0", true, false)]
        [DataRow("false", true, false)]
        [DataRow("invalid", true, false)]
        [DataRow(null, true, false)]
        [DataRow("auto", true, true)]
        [DataRow("AUTO", true, true)]
        [DataRow("auto", false, false)]
        public void RedirectIsOptInWithAgentAutoMode(string? value, bool isAgentEnvironment, bool expected)
        {
            ToolCommandAliases.GetRedirectEnabled(value, () => isAgentEnvironment).Should().Be(expected);
        }

        [TestMethod]
        [DataRow("build", "buildx", "true", "true")]
        [DataRow("test", "testx", "false", "true")]
        [DataRow("testx", "testx", "true", "true")]
        [DataRow("build", "buildx", "true", "auto")]
        [DataRow("test", "testx", "false", "auto")]
        public void ToolDoesNotInheritRedirectSwitch(string command, string alias, string enableAot, string value)
        {
            string directory = TestAssetsManager.CreateTestDirectory().Path;
            string variable = ToolCommandAliases.RedirectEnvironmentVariable;
            if (OperatingSystem.IsWindows())
            {
                File.WriteAllText(
                    Path.Combine(directory, $"dotnet-{alias}.cmd"),
                    $"@echo off\r\nif not \"%{variable}%\"==\"0\" exit /b 31\r\necho {alias} %*\r\n");
            }
            else
            {
                string path = Path.Combine(directory, $"dotnet-{alias}");
                File.WriteAllText(path, $"#!/bin/sh\nif [ \"${variable}\" != 0 ]; then exit 31; fi\nprintf '{alias} %s\\n' \"$*\"\n");
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            new DotnetCommand(Log, command, "App.csproj", "--no-server")
                .WithWorkingDirectory(directory)
                .WithEnvironmentVariable("PATH", directory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"))
                .WithEnvironmentVariable("DOTNET_CLI_ENABLEAOT", enableAot)
                .WithEnvironmentVariable(variable, value)
                .WithEnvironmentVariable("AI_AGENT", "github_copilot_app_agent")
                .Execute()
                .Should().Pass().And.HaveStdOutContaining($"{alias} App.csproj --no-server");
        }
    }
}
