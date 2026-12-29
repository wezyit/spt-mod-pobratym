using Xunit;

namespace Pobratym.Tests;

public sealed class JsonFieldsTests
{
    private const string Reply = """{"intent": "peace", "persuasion": -0.4, "gift": 2, "yes": "Dai, \"amico\" {vai}, ok\\", "extra": {"a": [1, "}"]}, "no": "Mai: scordatelo"}""";

    /// <summary>However the network cuts it, down to one letter at a time.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(1000)]
    public void GivesEveryFieldOnceAndInOrder(int size)
    {
        var fields = new JsonFields();
        var found = Reply.Chunk(size).SelectMany(piece => fields.Add(new string(piece))).ToList();
        Assert.Equal(["intent", "persuasion", "gift", "yes", "extra", "no"], found.Select(f => f.Name));
        Assert.Equal(-0.4, found[1].Value.GetDouble(), 3);
        Assert.Equal("Dai, \"amico\" {vai}, ok\\", found[3].Value.GetString());
        Assert.Equal("Mai: scordatelo", found[5].Value.GetString());
        Assert.Equal(Reply, fields.Reply);
    }

    [Fact]
    public void ATextIsReadyAtItsClosingQuote()
    {
        var fields = new JsonFields();
        Assert.Empty(fields.Add("{\"yes\": \"Va bene"));
        Assert.Equal("Va bene.", Assert.Single(fields.Add(".\"")).Value.GetString());
    }

    [Theory]
    [InlineData("```json\n{\"a\": 1}\n```")]
    [InlineData("<think>forse {\"b\": 2}</think>{\"a\": 1}")]
    public void SkipsWhatIsAroundTheObject(string reply)
    {
        var fields = new JsonFields();
        Assert.Equal("a", Assert.Single(reply.SelectMany(c => fields.Add(c.ToString()))).Name);
    }

    [Fact]
    public void BrokenJsonGivesNothing() => Assert.Empty(new JsonFields().Add("{intent: peace, yes}"));
}
