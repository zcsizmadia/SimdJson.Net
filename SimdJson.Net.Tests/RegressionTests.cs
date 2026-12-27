namespace SimdJson.Tests;

// ─── Error-code translation ───────────────────────────────────────────────────

public class ErrorTranslationTests
{
    [Test]
    public async Task IsNull_OnMalformedAtom_ThrowsInsteadOfCrashing()
    {
        // "nax" starts like "null" but is not an atom; simdjson reports INCORRECT_TYPE.
        // The bridge must translate it rather than let a C++ exception escape.
        using var doc = SimdJsonParser.Shared.Parse("""{"a":nax}""");
        using var val = doc.GetField("a");
        await Assert.That(() => val.IsNull()).Throws<SimdJsonException>();
    }

    [Test]
    public async Task TrailingContent_ReportsDedicatedErrorCode()
    {
        using var doc = SimdJsonParser.Shared.Parse("1 2");
        var ex = await Assert.That(() => doc.GetInt64()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-13);
    }

    [Test]
    public async Task NumberOutOfRange_ReportsDedicatedErrorCode()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"n":5000000000}""");
        using var val = doc.GetField("n");
        var ex = await Assert.That(() => val.GetInt32()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-10);
    }

    [Test]
    [Arguments(-10, "Number out of range.")]
    [Arguments(-11, "Native memory allocation failed.")]
    [Arguments(-12, "Maximum JSON nesting depth exceeded.")]
    [Arguments(-13, "Unexpected trailing content after the JSON value.")]
    public async Task SimdJsonException_NewCodes_HaveMessages(int code, string expected)
    {
        await Assert.That(new SimdJsonException(code).Message).IsEqualTo(expected);
    }
}

// ─── Raw token / raw string trimming ──────────────────────────────────────────

public class RawTokenTests
{
    [Test]
    public async Task GetRawJsonString_WithTrailingWhitespace_ReturnsOnlyStringBody()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"s": "hi"  }""");
        using var val = doc.GetField("s");
        await Assert.That(val.GetRawJsonString()).IsEqualTo("hi");
    }

    [Test]
    public async Task GetRawJsonString_EscapedContent_KeepsEscapes()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"s":"a\nb"}""");
        using var val = doc.GetField("s");
        await Assert.That(val.GetRawJsonString()).IsEqualTo("a\\nb");
    }

    [Test]
    public async Task GetRawJsonToken_Number_WithTrailingWhitespace_IsTrimmed()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"n": 1234 }""");
        using var val = doc.GetField("n");
        await Assert.That(val.GetRawJsonToken()).IsEqualTo("1234");
    }

    [Test]
    public async Task GetRawJsonToken_BigInteger_RoundTrips()
    {
        const string big = "123456789012345678901234567890";
        using var doc = SimdJsonParser.Shared.Parse($$"""{"n": {{big}} }""");
        using var val = doc.GetField("n");
        await Assert.That(val.GetNumberType()).IsEqualTo(JsonNumberType.BigInteger);
        await Assert.That(val.GetRawJsonToken()).IsEqualTo(big);
    }
}

// ─── Numbers ──────────────────────────────────────────────────────────────────

public class NumberConversionTests
{
    [Test]
    public async Task JsonNumber_AsDouble_BigInteger_Throws()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"n":123456789012345678901234567890}""");
        using var val = doc.GetField("n");
        var n = val.GetNumber();
        await Assert.That(() => n.AsDouble()).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task GetDecimal_KeepsPrecisionBeyondDouble()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"d":123456789012345678901234.5}""");
        using var val = doc.GetField("d");
        await Assert.That(val.GetDecimal()).IsEqualTo(123456789012345678901234.5m);
    }

    [Test]
    public async Task GetDecimal_SmallValue_Works()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"d":3.14}""");
        using var val = doc.GetField("d");
        await Assert.That(val.GetDecimal()).IsEqualTo(3.14m);
    }

    [Test]
    public async Task GetDecimal_OutOfDecimalRange_ThrowsSimdJsonException()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"d":1e40}""");
        using var val = doc.GetField("d");
        var ex = await Assert.That(() => val.GetDecimal()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-10);
    }

    [Test]
    public async Task GetDecimal_NotANumber_ThrowsIncorrectType()
    {
        using var doc = SimdJsonParser.Shared.Parse("""{"s":"x"}""");
        using var val = doc.GetField("s");
        var ex = await Assert.That(() => val.GetDecimal()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-2);
    }
}

// ─── Array.At index semantics ─────────────────────────────────────────────────

public class ArrayAtIndexTests
{
    [Test]
    public async Task At_IsAbsolute_NotRelativeToCursor()
    {
        using var doc = SimdJsonParser.Shared.Parse("""[100,200,300]""");
        using var arr = doc.GetArray();
        using (var third = arr.At(2))
        {
            await Assert.That(third.GetInt64()).IsEqualTo(300L);
        }

        using var first = arr.At(0);
        await Assert.That(first.GetInt64()).IsEqualTo(100L);
    }

    [Test]
    public async Task At_SameIndexTwice_ReturnsSameValue()
    {
        using var doc = SimdJsonParser.Shared.Parse("""[7,8,9]""");
        using var arr = doc.GetArray();
        using (var a = arr.At(1))
        {
            await Assert.That(a.GetInt64()).IsEqualTo(8L);
        }

        using var b = arr.At(1);
        await Assert.That(b.GetInt64()).IsEqualTo(8L);
    }
}

// ─── simdjson 5.x upstream fixes ─────────────────────────────────────────────

public class UpstreamFixTests
{
    [Test]
    [Arguments("1e00000000000000000001", 10.0)]
    [Arguments("1e-00000000000000000001", 0.1)]
    [Arguments("0e99999999999999999999", 0.0)]
    public async Task GetDouble_ExponentWiderThan19Digits_Parses(string json, double expected)
    {
        // simdjson 5.1.0 (simdjson#2991) accepts exponents written with more than 19 digits.
        using var doc = SimdJsonParser.Shared.Parse($"{{\"n\":{json}}}");
        using var val = doc.GetField("n");
        await Assert.That(val.GetDouble()).IsEqualTo(expected);
    }

    [Test]
    [Arguments("falsx")]
    [Arguments("fals ")]
    public async Task GetBool_RootWithInvalidFifthChar_Throws(string json)
    {
        // Before simdjson 5.0.6 (simdjson#2940) the root getter read these as false.
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse(json);
        var ex = await Assert.That(() => doc.GetBool()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-2);
    }

    [Test]
    public async Task GetField_KeyHoldingUnescapedQuote_DoesNotMatchNextValue()
    {
        // Before simdjson 5.2.0 (simdjson#3032) the key ran past the closing quote and matched "token".
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":1,"token":"s3cr3t"}""");
        var ex = await Assert.That(() => doc.GetField("token\":")).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-3);
    }

    [Test]
    public async Task AtPath_KeyHoldingUnescapedQuote_DoesNotMatchNextValue()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":1,"token":"s3cr3t"}""");
        var ex = await Assert.That(() => doc.AtPath("$.token\":")).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-3);
    }

    [Test]
    public async Task AtPath_DollarAlone_SelectsTheRoot()
    {
        // simdjson 5.2.0 (simdjson#3071) accepts "$" as the root selector.
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":{"b":7}}""");
        using var root = doc.AtPath("$");
        await Assert.That(root.ValueKind).IsEqualTo(JsonValueKind.Object);
        using var a = root.GetField("a");
        using var self = a.AtPath("$");
        using var b = self.AtPath("$.b");
        await Assert.That(b.GetInt64()).IsEqualTo(7L);
    }

    [Test]
    public async Task ForEachAtPath_DollarAlone_YieldsTheRootOnce()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("[1,2,3]");
        var kinds = new List<JsonValueKind>();
        doc.ForEachAtPath("$", v => kinds.Add(v.ValueKind));
        await Assert.That(kinds).IsEquivalentTo(new[] { JsonValueKind.Array });
    }

    [Test]
    [Arguments("$['a']['b']")]
    [Arguments("$[\"a\"][\"b\"]")]
    [Arguments("$['a'].b")]
    public async Task AtPath_BracketQuotedKeys_AreUnquoted(string path)
    {
        // Before simdjson 5.2.0 (simdjson#3038) the quotes stayed in the key, so "$['a']['b']"
        // looked up 'a' and 'b' with their quotes and found the planted 9.
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":{"b":1},"'a'":{"'b'":9}}""");
        using var val = doc.AtPath(path);
        await Assert.That(val.GetInt64()).IsEqualTo(1L);
    }

    [Test]
    public async Task InStringGetters_OnBareNumber_ReportIncorrectType()
    {
        // Before simdjson 5.2.0 (simdjson#3018) these skipped the opening quote unchecked and
        // reported NUMBER_ERROR (-6).
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":512,"b":512,"c":512}""");
        using var a = doc.GetField("a");
        var ex = await Assert.That(() => a.GetUInt64InString()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-2);
        using var b = doc.GetField("b");
        ex = await Assert.That(() => b.GetInt64InString()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-2);
        using var c = doc.GetField("c");
        ex = await Assert.That(() => c.GetDoubleInString()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-2);
    }

    [Test]
    [Arguments(JsonStreamFormat.CommaDelimited, ",", "\"0123456789abcdefghijklmn\"")]
    [Arguments(JsonStreamFormat.CommaDelimited, ",", "[1,2,3,4,5,6,7,8,9,10,11]")]
    public async Task OpenStream_WhitespaceBeforeDocumentCutByBatch_ContinuesTheStream(
        JsonStreamFormat format, string separator, string middle)
    {
        // Before simdjson 5.3.0 (simdjson#3095) a batch holding only white space and the start of
        // a cut document reported CAPACITY and ended the stream.
        string json = "\"a\"" + separator + new string(' ', 40) + middle + separator + " \"b\"";
        using var stream = NdjsonParser.OpenStream(System.Text.Encoding.UTF8.GetBytes(json),
            new NdjsonParserOptions { StreamFormat = format, BatchSize = 32 });

        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.Current!.GetString()).IsEqualTo("a");
        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.Current!.GetRawJson()).IsEqualTo(middle);
        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.Current!.GetString()).IsEqualTo("b");
        await Assert.That(stream.MoveNext()).IsFalse();
    }

    [Test]
    public async Task OpenStream_CommaDelimitedStringCutByBatchAfterCommas_IsOneDocument()
    {
        // Before simdjson 5.4.1 (simdjson#3170) a batch holding only commas and the start of a
        // string cut by the batch end resumed inside the string and parsed its contents as
        // documents: [1, 2, 3], then aaaaa, and 42 was lost.
        string json = "," + new string(' ', 29) + "\" [1, 2, 3], aaaaa, \" , 42";
        using var stream = NdjsonParser.OpenStream(System.Text.Encoding.UTF8.GetBytes(json),
            new NdjsonParserOptions { StreamFormat = JsonStreamFormat.CommaDelimited, BatchSize = 32 });

        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.Current!.GetString()).IsEqualTo(" [1, 2, 3], aaaaa, ");
        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.Current!.GetInt64()).IsEqualTo(42L);
        await Assert.That(stream.MoveNext()).IsFalse();
    }

    [Test]
    [Arguments(32)]
    [Arguments(35)]
    [Arguments(39)]
    public async Task OpenStream_CommaDelimitedScalarBeforeStringCutByBatch_IsReadable(int batchSize)
    {
        // Before simdjson 5.6.0 (simdjson#3262) the last scalar of a batch that ended inside a
        // string was read as an empty token: GetInt64 on 103 reported INCORRECT_TYPE.
        using var stream = NdjsonParser.OpenStream("101,102,103,\"abcdefghijklmnopqrstuvwxyz\""u8,
            new NdjsonParserOptions { StreamFormat = JsonStreamFormat.CommaDelimited, BatchSize = batchSize });

        for (long expected = 101; expected <= 103; expected++)
        {
            await Assert.That(stream.MoveNext()).IsTrue();
            await Assert.That(stream.Current!.GetInt64()).IsEqualTo(expected);
        }
        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.Current!.GetString()).IsEqualTo("abcdefghijklmnopqrstuvwxyz");
        await Assert.That(stream.MoveNext()).IsFalse();
    }

    [Test]
    [Arguments("{\"a\":1}")]
    [Arguments("[1]")]
    [Arguments("1")]
    [Arguments("\"x\"")]
    public async Task OpenStream_DocumentReadToTheEnd_DoesNotRestartTheStream(string json)
    {
        // A document read to its end is at depth 0, like an abandoned one. StreamNext took it for
        // abandoned and restarted at the next line, which made streams quadratic. The restart
        // shows here because it skips the rest of the line, and with it the second document.
        using var stream = NdjsonParser.OpenStream(System.Text.Encoding.UTF8.GetBytes(json + " 42\n43"),
            new NdjsonParserOptions { StreamFormat = JsonStreamFormat.NewlineDelimited });

        await Assert.That(stream.MoveNext()).IsTrue();
        ReadToTheEnd(stream.Current!);
        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.Current!.GetInt64()).IsEqualTo(42L);
        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.Current!.GetInt64()).IsEqualTo(43L);
        await Assert.That(stream.MoveNext()).IsFalse();

        static void ReadToTheEnd(JsonDocument doc)
        {
            switch (doc.ValueKind)
            {
                case JsonValueKind.Object:
                    using (var obj = doc.GetObject())
                        foreach (var property in obj)
                            using (var value = property.Value) value.GetInt64();
                    break;
                case JsonValueKind.Array:
                    using (var array = doc.GetArray())
                        foreach (var item in array)
                            using (item) item.GetInt64();
                    break;
                case JsonValueKind.String:
                    doc.GetString();
                    break;
                default:
                    doc.GetInt64();
                    break;
            }
        }
    }

    [Test]
    [Arguments("{\"a\":1}\n:\n{\"a\":3}", 0)]
    [Arguments("{\"a\":1}\n:\n{\"a\":3}", 32)]
    [Arguments(":\n{\"a\":1}\n{\"a\":3}", 0)]
    [Arguments("{\"a\":1}\n: 7\n:\n{\"a\":3}\n:", 0)]
    [Arguments("{\"a\":1}\n: 7\n:\n{\"a\":3}\n:", 32)]
    [Arguments("{\"a\":1}\n,\n{\"a\":3}\n,", 0)]
    [Arguments("{\"a\":1}\n                              \n:\n{\"a\":3}", 32)]
    public async Task Parse_NewlineDelimitedStrayPunctuationLine_SkipsOnlyThatLine(string json, int batchSize)
    {
        // Since simdjson 5.5.0 (simdjson#3250) a stray colon is an error of the stream rather than
        // a bad document, which ended the iteration and lost the lines after it.
        var values = NdjsonParser.Parse(System.Text.Encoding.UTF8.GetBytes(json),
            static doc =>
            {
                using var val = doc.GetField("a");
                return val.GetInt64();
            },
            new NdjsonParserOptions { StreamFormat = JsonStreamFormat.NewlineDelimited, BatchSize = batchSize });

        await Assert.That(string.Join(",", values)).IsEqualTo("1,3");
    }

    [Test]
    public async Task OpenStream_NewlineDelimitedStrayColon_ThrowsThenContinuesAtTheNextLine()
    {
        using var stream = NdjsonParser.OpenStream("{\"a\":1}\n:\n{\"a\":3}"u8,
            new NdjsonParserOptions { StreamFormat = JsonStreamFormat.NewlineDelimited });

        await Assert.That(stream.MoveNext()).IsTrue();
        var ex = await Assert.That(() => stream.MoveNext()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-6);
        await Assert.That(stream.MoveNext()).IsTrue();
        await Assert.That(stream.CurrentIndex).IsEqualTo((nuint)10);
        await Assert.That(stream.MoveNext()).IsFalse();
    }

    [Test]
    [Arguments("NaN")]
    [Arguments("nan")]
    [Arguments("Infinity")]
    [Arguments("inf")]
    public async Task ValueKind_NonFiniteToken_IsNumberEvenWhenStrict(string token)
    {
        // simdjson 5.3.0 (simdjson#3133) reports NaN and Infinity as numbers when they are compiled
        // in, which they always are here. Before, "nan" was Null and "NaN"/"Infinity" Unknown.
        // The getters still reject them unless AllowNanInfinity is set.
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse($"{{\"n\":{token}}}");
        using var val = doc.GetField("n");
        await Assert.That(val.ValueKind).IsEqualTo(JsonValueKind.Number);
        await Assert.That(() => val.GetNumberType()).Throws<SimdJsonException>();
        var ex = await Assert.That(() => val.GetDouble()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-2);
    }

    [Test]
    public async Task ValueKind_NonFiniteRoot_IsNumber()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("NaN");
        await Assert.That(doc.ValueKind).IsEqualTo(JsonValueKind.Number);
    }
}