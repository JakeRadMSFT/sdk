// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Microsoft.DotNet.Cli.Commands.Tool.Execute;
using Parser = Microsoft.DotNet.Cli.Parser;

namespace Microsoft.DotNet.Tests.ParserTests
{
    [TestClass]
    public class ToolCommandAliasesTests
    {
        [TestMethod]
        [DataRow("buildx", "Microsoft.DotNet.BuildX")]
        [DataRow("testx", "Microsoft.DotNet.TestX")]
        public void AliasedCommandParsesAsPrereleaseToolExecuteFromInternalFeed(string command, string expectedPackageId)
        {
            string[] args = [command, "App.csproj", "--no-server", "--", "--filter", "Name=A"];

            var result = ToolCommandAliases.TryParseAsToolExecute(Parser.Parse(args), args);

            result.Should().NotBeNull();
            result!.Errors.Should().BeEmpty();
            var definition = Assert.IsExactInstanceOfType<ToolExecuteCommandDefinition>(result.CommandResult.Command);
            result.GetValue(definition.PackageIdentityArgument).Id.Should().Be(expectedPackageId);
            result.GetValue(definition.PrereleaseOption).Should().BeTrue();
            result.GetValue(definition.SourceOption).Should().Equal(ToolCommandAliases.InternalToolingSource);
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
        [DataRow("build", "DOTNET_CLI_BUILD_COMMAND", "buildx")]
        [DataRow("test", "DOTNET_CLI_TEST_COMMAND", "testx")]
        public void BuiltInCommandRedirectsWhenEnvironmentVariableIsSet(string command, string variable, string target)
        {
            string[] args = ["-d", command, "App.csproj", "-c", "Release", "--", command];

            var redirected = ToolCommandAliases.TryRedirectBuiltInCommand(
                Parser.Parse(args), args, name => name == variable ? target : null, out string? environmentVariable);

            redirected.Should().Equal("-d", target, "App.csproj", "-c", "Release", "--", command);
            environmentVariable.Should().Be(variable);
        }

        [TestMethod]
        [DataRow("build", null)]
        [DataRow("build", "")]
        [DataRow("build", "build")]
        [DataRow("publish", "buildx")]
        public void BuiltInCommandIsNotRedirected(string command, string? target)
        {
            string[] args = [command];

            ToolCommandAliases.TryRedirectBuiltInCommand(Parser.Parse(args), args, _ => target, out string? environmentVariable)
                .Should().BeNull();
            environmentVariable.Should().BeNull();
        }
    }
}
