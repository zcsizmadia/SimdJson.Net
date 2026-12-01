using System.Globalization;
using System.Text;

namespace SimdJson.Tests;

internal sealed class RecordingVisitor : IJsonVisitor
{
    public List<string> Events { get; } = new();

    public void OnStartObject() => Events.Add("{");
    public void OnEndObject(int propertyCount) => Events.Add($"}}{propertyCount}");
    public void OnStartArray() => Events.Add("[");
    public void OnEndArray(int elementCount) => Events.Add($"]{elementCount}");
    public void OnPropertyName(ReadOnlySpan<byte> utf8Name) => Events.Add("key:" + Encoding.UTF8.GetString(utf8Name));
    public void OnString(ReadOnlySpan<byte> utf8Value) => Events.Add("str:" + Encoding.UTF8.GetString(utf8Value));
    public void OnInt64(long value) => Events.Add("i64:" + value.ToString(CultureInfo.InvariantCulture));
    public void OnUInt64(ulong value) => Events.Add("u64:" + value.ToString(CultureInfo.InvariantCulture));
    public void OnDouble(double value) => Events.Add("f64:" + value.ToString("R", CultureInfo.InvariantCulture));
    public void OnBoolean(bool value) => Events.Add(value ? "true" : "false");
    public void OnNull() => Events.Add("null");
}

internal struct CountingVisitor : IJsonVisitor
{
    public int Values;
    public long Sum;

    public void OnStartObject() { }
    public void OnEndObject(int propertyCount) => Values++;
    public void OnStartArray() { }
    public void OnEndArray(int elementCount) => Values++;
    public void OnPropertyName(ReadOnlySpan<byte> utf8Name) { }
    public void OnString(ReadOnlySpan<byte> utf8Value) => Values++;
    public void OnInt64(long value) { Values++; Sum += value; }
    public void OnUInt64(ulong value) => Values++;
    public void OnDouble(double value) => Values++;
    public void OnBoolean(bool value) => Values++;
    public void OnNull() => Values++;
}

internal sealed class ThrowingVisitor(int throwAfter) : IJsonVisitor
{
    private int _seen;
    private void Tick() { if (++_seen == throwAfter) throw new InvalidOperationException("stop"); }

    public void OnStartObject() => Tick();
    public void OnEndObject(int propertyCount) => Tick();
    public void OnStartArray() => Tick();
    public void OnEndArray(int elementCount) => Tick();
    public void OnPropertyName(ReadOnlySpan<byte> utf8Name) => Tick();
    public void OnString(ReadOnlySpan<byte> utf8Value) => Tick();
    public void OnInt64(long value) => Tick();
    public void OnUInt64(ulong value) => Tick();
    public void OnDouble(double value) => Tick();
    public void OnBoolean(bool value) => Tick();
    public void OnNull() => Tick();
}

public class VisitTests
{
    [Test]
    public async Task Visit_Document_ReportsEveryValueInOrder()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":1,"b":[true,false,null,"x"],"c":{"d":-2.5,"e":18446744073709551615},"f":[]}""");
        var visitor = new RecordingVisitor();
        doc.Visit(visitor);
        await Assert.That(visitor.Events).IsEquivalentTo(new[]
        {
            "{",
            "key:a", "i64:1",
            "key:b", "[", "true", "false", "null", "str:x", "]4",
            "key:c", "{", "key:d", "f64:-2.5", "key:e", "u64:18446744073709551615", "}2",
            "key:f", "[", "]0",
            "}4",
        }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Visit_EscapedKeysAndStrings_AreUnescaped()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"k\"ey":"line\nbreak","é":"😀"}""");
        var visitor = new RecordingVisitor();
        doc.Visit(visitor);
        await Assert.That(visitor.Events).IsEquivalentTo(new[]
        {
            "{", "key:k\"ey", "str:line\nbreak", "key:é", "str:😀", "}2",
        }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("42", "i64:42")]
    [Arguments("\"s\"", "str:s")]
    [Arguments("true", "true")]
    [Arguments("null", "null")]
    [Arguments("1.5", "f64:1.5")]
    public async Task Visit_ScalarRoot_ReportsTheScalar(string json, string expected)
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse(json);
        var visitor = new RecordingVisitor();
        doc.Visit(visitor);
        await Assert.That(visitor.Events).IsEquivalentTo(new[] { expected });
    }

    [Test]
    public async Task Visit_StructVisitorByRef_KeepsItsState()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("[1,2,3,[4,5]]");
        var visitor = new CountingVisitor();
        doc.Visit(ref visitor);
        await Assert.That(visitor.Sum).IsEqualTo(15L);
        await Assert.That(visitor.Values).IsEqualTo(7);
    }

    [Test]
    public async Task Visit_ManyValues_SpanSeveralBatches()
    {
        // The bridge hands tokens over in batches of 512. Escaped strings are unescaped into the
        // parser's buffer, so those in early batches must still be intact when late ones arrive.
        var json = new StringBuilder("[");
        for (int i = 0; i < 5000; i++)
        {
            if (i > 0) json.Append(',');
            json.Append("{\"n\":").Append(i).Append(",\"s\":\"a\\tb").Append(i).Append("\"}");
        }
        json.Append(']');

        using var parser = new SimdJsonParser();
        using var doc = parser.Parse(json.ToString());
        var strings = new List<string>();
        var visitor = new StringCollector(strings);
        doc.Visit(visitor);

        await Assert.That(visitor.Sum).IsEqualTo(5000L * 4999 / 2);
        await Assert.That(strings.Count).IsEqualTo(5000);
        await Assert.That(strings[0]).IsEqualTo("a\tb0");
        await Assert.That(strings[4999]).IsEqualTo("a\tb4999");
    }

    private sealed class StringCollector(List<string> strings) : IJsonVisitor
    {
        public long Sum;
        public void OnStartObject() { }
        public void OnEndObject(int propertyCount) { }
        public void OnStartArray() { }
        public void OnEndArray(int elementCount) { }
        public void OnPropertyName(ReadOnlySpan<byte> utf8Name) { }
        public void OnString(ReadOnlySpan<byte> utf8Value) => strings.Add(Encoding.UTF8.GetString(utf8Value));
        public void OnInt64(long value) => Sum += value;
        public void OnUInt64(ulong value) { }
        public void OnDouble(double value) { }
        public void OnBoolean(bool value) { }
        public void OnNull() { }
    }

    [Test]
    public async Task Visit_ThenRead_DocumentIsRewound()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":1,"b":2}""");
        doc.Visit(new RecordingVisitor());
        using var b = doc.GetField("b");
        await Assert.That(b.GetInt64()).IsEqualTo(2L);
    }

    [Test]
    [Arguments("""{"a":[1,2,tru]}""")]
    [Arguments("""{"a":"x\q"}""")]
    [Arguments("""{"a":1.}""")]
    public async Task Visit_InvalidValue_Throws(string json)
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse(json);
        await Assert.That(() => doc.Visit(new RecordingVisitor())).Throws<SimdJsonException>();
    }

    [Test]
    public async Task Visit_TrailingContent_Throws()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("[1] 2");
        var ex = await Assert.That(() => doc.Visit(new RecordingVisitor())).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-13);
    }

    [Test]
    public async Task Visit_VisitorThrows_ExceptionPropagatesAndDocumentStaysUsable()
    {
        var json = "[" + string.Join(",", Enumerable.Range(0, 2000)) + "]";
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse(json);

        var ex = await Assert.That(() => doc.Visit(new ThrowingVisitor(1500))).Throws<InvalidOperationException>();
        await Assert.That(ex!.Message).IsEqualTo("stop");

        var counter = new CountingVisitor();
        doc.Visit(ref counter);
        await Assert.That(counter.Values).IsEqualTo(2001);
    }

    [Test]
    [Arguments("NaN")]
    [Arguments("-Infinity")]
    public async Task Visit_NonFinite_IsAnErrorByDefault(string token)
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse($"[{token}]");
        var ex = await Assert.That(() => doc.Visit(new RecordingVisitor())).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-6);
    }

    [Test]
    public async Task Visit_NonFinite_IsReportedWhenAllowed()
    {
        using var parser = new SimdJsonParser { AllowNanInfinity = true };
        using var doc = parser.Parse("[NaN,-Infinity]");
        var visitor = new RecordingVisitor();
        doc.Visit(visitor);
        await Assert.That(visitor.Events).IsEquivalentTo(new[] { "[", "f64:NaN", "f64:-Infinity", "]2" },
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Visit_DeeperThanMaxDepth_Throws()
    {
        using var parser = new SimdJsonParser();
        parser.Allocate(64 * 1024, 3);
        using var doc = parser.Parse("[[[[1]]]]");
        var ex = await Assert.That(() => doc.Visit(new RecordingVisitor())).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-12);
    }

    [Test]
    public async Task Visit_NullVisitor_Throws()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("[]");
        await Assert.That(() => doc.Visit(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Visit_DisposedDocument_Throws()
    {
        using var parser = new SimdJsonParser();
        var doc = parser.Parse("[]");
        doc.Dispose();
        await Assert.That(() => doc.Visit(new RecordingVisitor())).Throws<ObjectDisposedException>();
    }

    [Test]
    public async Task ValueVisit_VisitsOnlyTheValue_AndReadingContinues()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":{"x":[1,2]},"b":7}""");
        using var a = doc.GetField("a");
        var visitor = new RecordingVisitor();
        a.Visit(visitor);
        await Assert.That(visitor.Events).IsEquivalentTo(new[] { "{", "key:x", "[", "i64:1", "i64:2", "]2", "}1" },
            TUnit.Assertions.Enums.CollectionOrdering.Matching);

        using var b = doc.GetField("b");
        await Assert.That(b.GetInt64()).IsEqualTo(7L);
    }

    [Test]
    public async Task ValueVisit_AfterTheValueWasRead_Throws()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":[1,2]}""");
        using var a = doc.GetField("a");
        using (var arr = a.GetArray())
        {
            foreach (var element in arr) { element.Dispose(); }
        }
        var ex = await Assert.That(() => a.Visit(new RecordingVisitor())).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-7);
    }

    [Test]
    public async Task ValueVisit_InWildcardCallback_Works()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""[{"n":1},{"n":2}]""");
        var counter = new CountingVisitor();
        doc.ForEachAtPath("$[*]", v => v.Visit(ref counter));
        await Assert.That(counter.Sum).IsEqualTo(3L);
    }

    [Test]
    [Arguments(JsonStreamFormat.WhitespaceDelimited)]
    [Arguments(JsonStreamFormat.NewlineDelimited)]
    [Arguments(JsonStreamFormat.CommaDelimited)]
    public async Task Visit_StreamDocuments_DoNotSeeTheNextDocumentAsTrailingContent(JsonStreamFormat format)
    {
        string sep = format == JsonStreamFormat.CommaDelimited ? "," : "\n";
        string input = "{\"n\":1}" + sep + "2" + sep + "[3]" + sep;
        using var stream = NdjsonParser.OpenStream(Encoding.UTF8.GetBytes(input),
            new NdjsonParserOptions { StreamFormat = format });
        var events = new List<string>();
        while (stream.MoveNext())
        {
            var visitor = new RecordingVisitor();
            stream.Current!.Visit(visitor);
            events.AddRange(visitor.Events);
        }
        await Assert.That(events).IsEquivalentTo(new[] { "{", "key:n", "i64:1", "}1", "i64:2", "[", "i64:3", "]1" },
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }
}

public class ValidateTests
{
    [Test]
    public async Task Validate_ValidDocument_Passes_AndDocumentIsReadable()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("""{"a":[1,2.5,"x\n",true,null,{"b":18446744073709551615}]}""");
        doc.Validate();
        using var a = doc.GetField("a");
        await Assert.That(a.CountElements()).IsEqualTo(6);
    }

    [Test]
    [Arguments("""{"a":1,"b":[1,2,tru]}""")]
    [Arguments("""{"a":1,"b":"\x"}""")]
    [Arguments("""{"a":1,"b":01}""")]
    [Arguments("""{"a":1,"b":nul}""")]
    public async Task Validate_ErrorInAValueParseDidNotRead_Throws(string json)
    {
        // On-Demand parsing is lazy: Parse accepts these, and reading "a" alone would succeed.
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse(json);
        await Assert.That(() => doc.Validate()).Throws<SimdJsonException>();
    }

    [Test]
    public async Task Validate_TrailingContent_Throws()
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse("{} {}");
        var ex = await Assert.That(() => doc.Validate()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-13);
    }

    [Test]
    public async Task Validate_DeeperThanMaxDepth_Throws()
    {
        using var parser = new SimdJsonParser();
        parser.Allocate(64 * 1024, 3);
        using var doc = parser.Parse("[[[[1]]]]");
        var ex = await Assert.That(() => doc.Validate()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-12);
    }

    [Test]
    [Arguments("NaN")]
    [Arguments("Infinity")]
    [Arguments("-inf")]
    public async Task Validate_NonFinite_IsAnErrorByDefault(string token)
    {
        using var parser = new SimdJsonParser();
        using var doc = parser.Parse($"{{\"a\":[1,{token}]}}");
        var ex = await Assert.That(() => doc.Validate()).Throws<SimdJsonException>();
        await Assert.That(ex!.ErrorCode).IsEqualTo(-6);
    }

    [Test]
    public async Task Validate_NonFinite_PassesWhenAllowed()
    {
        using var parser = new SimdJsonParser { AllowNanInfinity = true };
        using var doc = parser.Parse("""{"a":[1,NaN,-Infinity]}""");
        doc.Validate();
        using var a = doc.GetField("a");
        await Assert.That(a.CountElements()).IsEqualTo(3);
    }

    [Test]
    public async Task Validate_StreamDocument_Passes()
    {
        using var stream = NdjsonParser.OpenStream("{\"a\":1}\n[2]\n"u8,
            new NdjsonParserOptions { StreamFormat = JsonStreamFormat.NewlineDelimited });
        int count = 0;
        while (stream.MoveNext())
        {
            stream.Current!.Validate();
            count++;
        }
        await Assert.That(count).IsEqualTo(2);
    }

    [Test]
    public async Task Validate_DisposedDocument_Throws()
    {
        using var parser = new SimdJsonParser();
        var doc = parser.Parse("[]");
        doc.Dispose();
        await Assert.That(() => doc.Validate()).Throws<ObjectDisposedException>();
    }
}
