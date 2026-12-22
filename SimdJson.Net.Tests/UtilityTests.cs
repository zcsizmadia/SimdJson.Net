using System.Collections;
using System.Text;

namespace SimdJson.Tests;

public class MinifyTests
{
    [Test]
    public async Task Minify_RemovesWhitespace()
    {
        var result = SimdJsonParser.Minify("""{ "a" : 1, "b" : 2 }""");
        await Assert.That(result).IsEqualTo("""{"a":1,"b":2}""");
    }

    [Test]
    public async Task Minify_AlreadyMinified_ReturnsSame()
    {
        var json = """{"x":1}""";
        var result = SimdJsonParser.Minify(json);
        await Assert.That(result).IsEqualTo(json);
    }

    [Test]
    public async Task Minify_Nested_RemovesAllWhitespace()
    {
        var result = SimdJsonParser.Minify("{\n  \"arr\": [\n    1,\n    2,\n    3\n  ]\n}");
        await Assert.That(result).IsEqualTo("""{"arr":[1,2,3]}""");
    }

    [Test]
    public async Task MinifyUtf8_ProducesCorrectBytes()
    {
        var input = System.Text.Encoding.UTF8.GetBytes("""{ "k" : "v" }""");
        var result = SimdJsonParser.MinifyUtf8(input);
        var str = System.Text.Encoding.UTF8.GetString(result);
        await Assert.That(str).IsEqualTo("""{"k":"v"}""");
    }

    [Test]
    public async Task Minify_PreservesStringsWithSpaces()
    {
        var result = SimdJsonParser.Minify("""{ "msg" : "hello world" }""");
        await Assert.That(result).IsEqualTo("""{"msg":"hello world"}""");
    }
}

// ─── UTF-8 validation tests ───────────────────────────────────────────────────

public class Utf8ValidationTests
{
    [Test]
    public async Task ValidateUtf8_AsciiBytes_ReturnsTrue()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("Hello, world!");
        await Assert.That(SimdJsonParser.ValidateUtf8(bytes)).IsTrue();
    }

    [Test]
    public async Task ValidateUtf8_ValidMultibyteBytes_ReturnsTrue()
    {
        // "こんにちは" is valid UTF-8
        var bytes = System.Text.Encoding.UTF8.GetBytes("こんにちは");
        await Assert.That(SimdJsonParser.ValidateUtf8(bytes)).IsTrue();
    }

    [Test]
    public async Task ValidateUtf8_InvalidBytes_ReturnsFalse()
    {
        // 0xFF is not valid in any UTF-8 sequence
        var bytes = new byte[] { 0x48, 0x65, 0x6C, 0x6C, 0x6F, 0xFF };
        await Assert.That(SimdJsonParser.ValidateUtf8(bytes)).IsFalse();
    }

    [Test]
    public async Task ValidateUtf8_EmptySpan_ReturnsTrue()
    {
        await Assert.That(SimdJsonParser.ValidateUtf8(ReadOnlySpan<byte>.Empty)).IsTrue();
    }

    [Test]
    public async Task ValidateUtf8_OverlongEncoding_ReturnsFalse()
    {
        // Overlong encoding of U+0000 (2-byte): 0xC0, 0x80
        var bytes = new byte[] { 0xC0, 0x80 };
        await Assert.That(SimdJsonParser.ValidateUtf8(bytes)).IsFalse();
    }

    [Test]
    public async Task ValidateUtf8_ValidEmojiBytes_ReturnsTrue()
    {
        // 😀 = U+1F600 encoded as 4-byte UTF-8: F0 9F 98 80
        var bytes = new byte[] { 0xF0, 0x9F, 0x98, 0x80 };
        await Assert.That(SimdJsonParser.ValidateUtf8(bytes)).IsTrue();
    }
}

// ─── Object Reset tests ───────────────────────────────────────────────────────

public class StripCommentsTests
{
    [Test]
    [Arguments("[1] // x", "[1]     ")]
    [Arguments("[1,/* x */2]", "[1,       2]")]
    [Arguments("[1, 2,]", "[1, 2 ]")]
    [Arguments("{\"a\":1, /* x */ }", "{\"a\":1          }")]
    [Arguments("// x\r\n[1]", "    \r\n[1]")]
    [Arguments("{\"u\":\"http://x/*y*/,]\"}", "{\"u\":\"http://x/*y*/,]\"}")]
    [Arguments("[1,,]", "[1,,]")]
    [Arguments("[,]", "[,]")]
    [Arguments("", "")]
    public async Task StripComments_ReplacesCommentsAndTrailingCommasWithSpaces(string json, string expected)
    {
        await Assert.That(SimdJsonParser.StripComments(json)).IsEqualTo(expected);

        var utf8 = SimdJsonParser.StripCommentsUtf8(System.Text.Encoding.UTF8.GetBytes(json));
        await Assert.That(System.Text.Encoding.UTF8.GetString(utf8)).IsEqualTo(expected);

        byte[] buffer = System.Text.Encoding.UTF8.GetBytes(json);
        SimdJsonParser.StripCommentsInPlace(buffer);
        await Assert.That(System.Text.Encoding.UTF8.GetString(buffer)).IsEqualTo(expected);
    }

    [Test]
    public async Task StripCommentsInPlace_ThenParseInPlace_LeavesThePaddingAlone()
    {
        byte[] json = System.Text.Encoding.UTF8.GetBytes("{\"a\":[1,2,], /* x */ \"b\":3, // y\n}");
        byte[] buffer = new byte[json.Length + SimdJsonParser.RequiredPadding];
        buffer.AsSpan().Fill((byte)'/');
        json.CopyTo(buffer, 0);

        SimdJsonParser.StripCommentsInPlace(buffer.AsSpan(0, json.Length));

        await Assert.That(buffer.AsSpan(json.Length).IndexOfAnyExcept((byte)'/')).IsEqualTo(-1);
        using var parser = new SimdJsonParser();
        using var doc = parser.ParseInPlace(buffer, json.Length);
        using var b = doc.GetField("b");
        await Assert.That(b.GetInt64()).IsEqualTo(3L);
    }

    [Test]
    public async Task StripComments_ResultParses()
    {
        string json = SimdJsonParser.StripComments("""
            {
                // The port.
                "port": 8080, /* default */
                "url": "https://example.com/",
            }
            """);
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse(json);
        using var port = doc.GetField("port");
        await Assert.That(port.GetInt64()).IsEqualTo(8080L);
        using var url = doc.GetField("url");
        await Assert.That(url.GetString()).IsEqualTo("https://example.com/");
    }

    [Test]
    public async Task StripCommentsUtf8_NonAsciiComment_KeepsLengthAndInput()
    {
        byte[] input = System.Text.Encoding.UTF8.GetBytes("[1, /* h\u00e9 \u20ac */ \"\u00e9\"]");
        byte[] copy = [.. input];

        var result = SimdJsonParser.StripCommentsUtf8(input);

        await Assert.That(result.Length).IsEqualTo(input.Length);
        await Assert.That(input.AsSpan().SequenceEqual(copy)).IsTrue();
        await Assert.That(System.Text.Encoding.UTF8.GetString(result).Replace(" ", "")).IsEqualTo("[1,\"\u00e9\"]");
    }

    [Test]
    [Arguments("[1] /* x", -15)]
    [Arguments("[\"x", -6)]
    public async Task StripComments_UnclosedInput_Throws(string json, int errorCode)
    {
        var ex = await Assert.That(() => SimdJsonParser.StripComments(json)).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(errorCode);

        ex = await Assert.That(() => SimdJsonParser.StripCommentsUtf8(System.Text.Encoding.UTF8.GetBytes(json)))
            .Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(errorCode);

        ex = await Assert.That(() => SimdJsonParser.StripCommentsInPlace(System.Text.Encoding.UTF8.GetBytes(json)))
            .Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(errorCode);
    }

    [Test]
    public async Task StripComments_Null_Throws()
    {
        await Assert.That(() => SimdJsonParser.StripComments(null!)).Throws<ArgumentNullException>();
    }
}
