using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Infrastructure;

/// <summary>The one place the shape of the panel's JSON answers is read.</summary>
public sealed class CyberPanelReplyReaderTests
{
    /// <summary>The command named in the failure messages.</summary>
    private const string Command = "createWebsite";

    /// <summary>An object answer keeps its scalar members as text and drops the rest.</summary>
    [Fact]
    public void Read_Object_FlattensTheScalars()
    {
        const string body = """
            {"status":1,"error_message":"None","ok":true,"nothing":null,"nested":{"a":1},"items":[1]}
            """;

        var reply = CyberPanelReplyReader.Read(Command, 200, body);

        Assert.Equal(200, reply.HttpStatus);
        Assert.Null(reply.Names);
        Assert.Equal("1", reply.Field("status"));
        Assert.Equal(1, reply.Number("status"));
        Assert.Equal("None", reply.Field("error_message"));
        Assert.Equal("true", reply.Field("ok"));
        Assert.Null(reply.Field("nothing"));
        Assert.Null(reply.Field("nested"));
        Assert.Null(reply.Number("error_message"));
    }

    /// <summary>A list answer gives its scalar entries.</summary>
    [Fact]
    public void Read_List_GivesTheNames()
    {
        var reply = CyberPanelReplyReader.Read(Command, 200, """["Default","Business",7,{"a":1}]""");

        Assert.NotNull(reply.Names);
        Assert.Equal(new[] { "Default", "Business", "7" }, reply.Names.ToArray());
        Assert.Empty(reply.Fields);
    }

    /// <summary>
    /// A body that is not JSON, or whose top level is a scalar, is not the panel's answer and throws a malformed answer
    /// whose message does not hold the body.
    /// </summary>
    /// <param name="body">The body.</param>
    [Theory]
    [InlineData("<html>secret-body-text</html>")]
    [InlineData("")]
    [InlineData("42")]
    [InlineData("\"text\"")]
    public void Read_NotAnObjectOrList_ThrowsAMalformedAnswer(string body)
    {
        var failure = Assert.Throws<CyberPanelApiException>(() => CyberPanelReplyReader.Read(Command, 200, body));

        Assert.Equal(CyberPanelFailureKind.MalformedAnswer, failure.Kind);
        Assert.Contains(Command, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-body-text", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>The website list is a JSON text inside a member; its entries are read.</summary>
    [Fact]
    public void ReadWebsites_ReadsTheEntries()
    {
        const string text = """
            [{"website":"example.test","php":"PHP 8.1","package":"starter","email":"a@b.test"},
            {"website":"shop.example.test"}]
            """;

        var websites = CyberPanelReplyReader.ReadWebsites(Command, 200, text);

        Assert.Equal(2, websites.Count);
        Assert.Equal("example.test", websites[0].Website);
        Assert.Equal("starter", websites[0].Package);
        Assert.Null(websites[1].Package);
    }

    /// <summary>
    /// A website list that is not a JSON list of websites, such as a null or a list with a null entry, is a malformed
    /// answer.
    /// </summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("""[{"website":"example.test"},null]""")]
    [InlineData("{\"website\":\"example.test\"}")]
    public void ReadWebsites_NotAList_ThrowsAMalformedAnswer(string text)
    {
        var failure = Assert.Throws<CyberPanelApiException>(
            () => CyberPanelReplyReader.ReadWebsites(Command, 200, text));

        Assert.Equal(CyberPanelFailureKind.MalformedAnswer, failure.Kind);
    }

    /// <summary>
    /// The printed form of an answer carries counts only, because the connection test answers with a token.
    /// </summary>
    [Fact]
    public void ToString_NeverPrintsAMember()
    {
        var reply = CyberPanelReplyReader.Read("verifyConn", 200, """{"verifyConn":1,"apiToken":"token-value-77"}""");

        Assert.DoesNotContain("token-value-77", reply.ToString(), StringComparison.Ordinal);
    }
}
