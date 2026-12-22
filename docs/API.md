# API Reference

Complete reference for the `SimdJson.Net` public API.

## Classes & types

| Type | Description |
|------|-------------|
| [SimdJsonParser](SimdJsonParser.md) | Main entry point — parse JSON, static utilities |
| [JsonDocument](JsonDocument.md) | Root result of a parse call; holds the document iterator |
| [JsonValue](JsonValue.md) | A single JSON value — scalar, array, or object |
| [JsonArray](JsonArray.md) | A JSON array with iteration and index access |
| [JsonObject](JsonObject.md) | A JSON object with field lookup and iteration |
| [NdjsonParser](NdjsonParser.md) | NDJSON (newline-delimited JSON): streaming, parallel, and in-memory batching |
| [JsonDocumentStream](NdjsonParser.md#jsondocumentstream) | Forward-only stream of documents from one in-memory buffer |
| `JsonStreamFormat` | Delimiter modes for the in-memory batching parser |
| [Numbers](Numbers.md) | `JsonNumberType` enum and `JsonNumber` struct |
| [Types & Errors](Types.md) | `JsonValueKind`, `JsonProperty`, `SimdJsonException` error codes |
| [Validating and visiting](Visiting.md) | `JsonDocument.Validate()`, `IJsonVisitor` and `Visit` |

## Key concepts

- **Parsing**: call `SimdJsonParser.Shared.Parse(json)` or `new SimdJsonParser().ParseAsync(stream)`.
- **Forward-only iterator**: simdjson On-Demand processes JSON in a single pass. Fields must be consumed in order, or use `GetField`/`this[key]` for order-insensitive lookup.
- **Dispose everything**: `JsonDocument`, `JsonValue`, `JsonArray`, and `JsonObject` all hold native handles. Always wrap in `using`.
- **One document per parser**: a parser instance can only hold one live document at a time.

For patterns, pitfalls, and detailed rules see [Design Notes](DesignNotes.md).

## Quick lookup

### Parsing

```csharp
using var doc = SimdJsonParser.Shared.Parse("""{"x":1}""");
using var doc = SimdJsonParser.Shared.Parse(utf8Span);
using var doc = parser.ParseInPlace(paddedBuffer, jsonLength); // zero-copy
using var doc = await parser.ParseAsync(stream, ct);
```

### Scalar access

```csharp
using var v = doc.GetField("name");
v.GetString();     v.GetStringSpan();
v.GetInt64();      v.GetUInt64();    v.GetDouble();
v.GetBool();       v.IsNull();
```

### Arrays

```csharp
using var arr = doc.GetArray();          // or val.GetArray()
foreach (var item in arr) { ...; item.Dispose(); }
using var el = arr.At(0);               // by index
Console.WriteLine(arr.Count);
Console.WriteLine(arr.IsEmpty());
```

### Objects

```csharp
using var obj = doc.GetObject();         // or val.GetObject()
using var val = obj.GetField("key");     // order-insensitive
obj.TryGetField("opt", out var opt);
foreach (var prop in obj) { ...; prop.Value.Dispose(); }
// prop.Name is unescaped; prop.EscapedName is what GetField matches against
```

### Pointers & paths

```csharp
using var v = doc.AtPointer("/store/items/0/name"); // RFC 6901
using var v = doc.AtPath("$.store.items[0].name");  // JSONPath
doc.TryAtPointer("/optional", out var v);
```

### Validating and visiting

```csharp
doc.Validate();               // check the whole document; Parse alone is lazy
doc.Visit(ref myVisitor);     // every value, in order, via IJsonVisitor
val.Visit(ref myVisitor);     // one value and its contents
```

### Numbers

```csharp
JsonNumber n = val.GetNumber();
// n.NumberType, n.AsDouble(), n.AsInt64(), n.AsUInt64()
// For BigInteger, use val.GetRawJsonToken() to preserve every digit.
```

### Utilities

```csharp
SimdJsonParser.GetVersion();           // "5.5.0"
SimdJsonParser.ActiveImplementation;   // "haswell" — SIMD kernel in use
SimdJsonParser.Minify(json);
SimdJsonParser.StripComments(jsonc);   // JSONC to JSON: comments and trailing commas become spaces
SimdJsonParser.ValidateUtf8(bytes);

parser.Allocate(capacity: 4 * 1024 * 1024, maxDepth: 64);
```

### Raw JSON string

```csharp
using var val = doc.GetField("key");
val.GetRawJsonString();      // escaped bytes as string, no surrounding quotes
val.GetRawJsonStringSpan();  // same, zero-allocation ReadOnlySpan<byte>
// "hello\nworld" in JSON → GetRawJsonString() returns @"hello\nworld" (backslash-n)
// GetString() returns "hello\nworld" (real newline)
```

### GetRawJsonSpan on containers

```csharp
using var arr = val.GetArray();
ReadOnlySpan<byte> raw = arr.GetRawJsonSpan();   // e.g. [1,2,3]

using var obj = val.GetObject();
ReadOnlySpan<byte> raw = obj.GetRawJsonSpan();   // e.g. {"a":1}

ReadOnlySpan<byte> raw = doc.GetRawJsonSpan();   // whole document
```

### Counting elements and fields

```csharp
// On a document
int n = doc.CountElements();   // root array: count elements (full scan)
int n = doc.CountFields();     // root object: count fields  (full scan)

// On a value
int n = val.CountElements();   // value must be an array
int n = val.CountFields();     // value must be an object
```

> **Note:** counting requires a full forward scan. After calling `CountElements`/`CountFields` the iterator is exhausted. Call `Rewind()` on the document to reset.

### Document scalar getters

```csharp
// Use when the root of the document is a bare scalar
string  s = doc.GetString();
bool    b = doc.GetBool();
bool    n = doc.IsNull();
double  d = doc.GetDouble();
float   f = doc.GetFloat();       // parsed directly to single precision
long    i = doc.GetInt64();
ulong   u = doc.GetUInt64();
int     i32 = doc.GetInt32();
uint    u32 = doc.GetUInt32();
sbyte   i8 = doc.GetSByte();
byte    u8 = doc.GetByte();
short   i16 = doc.GetInt16();
ushort  u16 = doc.GetUInt16();

// Trailing content after a root array or object
bool clean = doc.AtEnd();   // check after fully consuming the root

// Numbers stored as JSON strings
long   i = doc.GetInt64InString();
ulong  u = doc.GetUInt64InString();
double d = doc.GetDoubleInString();

// Direct element access on a root array
using var val = doc.At(2);   // 0-based index
```

### Integer getters

```csharp
int  i = val.GetInt32();             // throws if not int32 or overflow
uint u = val.GetUInt32();            // throws if not uint32 or overflow
sbyte i8 = val.GetSByte();           // throws if not int8 or overflow
byte u8 = val.GetByte();             // throws if not uint8 or overflow
short i16 = val.GetInt16();          // throws if not int16 or overflow
ushort u16 = val.GetUInt16();        // throws if not uint16 or overflow
val.TryGetInt32(out int  v);         // returns false on type mismatch or overflow
val.TryGetUInt32(out uint v);        // returns false on type mismatch or overflow
val.TryGetSByte(out sbyte v8);       // narrow getters also have TryGet variants
```

### Wildcard path iteration

```csharp
// Visit every element of an array
doc.ForEachAtPath("$[*]", v => Console.WriteLine(v.GetInt64()));

// Extract one field from each object in an array
doc.ForEachAtPath("$.items[*].name", v => Console.WriteLine(v.GetString()));

// Visit all field values of an object
doc.ForEachAtPath("$.*", v => Console.WriteLine(v.GetDouble()));

// Start from a value instead of the document root
using var arrVal = doc.GetField("data");
arrVal.ForEachAtPath("$[*]", v => results.Add(v.GetString()));

// Start from an array or object handle
using var arr = val.GetArray();
arr.ForEachAtPath("$[*]", v => results.Add(v.GetInt64()));

using var obj = val.GetObject();
obj.ForEachAtPath("$.*", v => results.Add(v.GetString()));
```

> The `JsonValue` passed to the callback is **borrowed**: valid only during the callback invocation. Do not dispose or store it.

### NDJSON (newline-delimited JSON)

```csharp
// Sequential — results arrive in file order
await foreach (var r in NdjsonParser.ParseAsync(stream, doc =>
{
    using var v = doc.GetField("name");
    return v.GetString();
}))
    Console.WriteLine(r);

// Parallel — results arrive in completion order; all CPU cores used
await foreach (var r in NdjsonParser.ParseParallelAsync(stream, doc =>
{
    using var v = doc.GetField("id");
    return v.GetInt64();
}))
    Console.WriteLine(r);

// Side-effect — parallel, no result projection
await NdjsonParser.ForEachAsync(stream, doc =>
{
    using var v = doc.GetField("score");
    Interlocked.Add(ref total, (long)v.GetDouble());
});

// Options
var opts = new NdjsonParserOptions
{
    MaxDegreeOfParallelism = 4,  // worker count (default: Environment.ProcessorCount)
    ChannelCapacity        = 64, // 0 = auto (DOP×4)
    ReadBufferSize         = 65_536,
    InitialLineBufferSize  = 4_096,
    SkipMalformedLines     = true,  // swallow bad JSON silently
    SkipEmptyLines         = true,
    LeaveOpen              = false, // dispose stream when done
};
```

```csharp
// In-memory batching parser (simdjson iterate_many) — faster, needs the whole input resident
byte[] ndjson = File.ReadAllBytes("events.ndjson");
List<long> ids = NdjsonParser.Parse(ndjson, doc =>
{
    using var v = doc.GetField("id");
    return v.GetInt64();
});

// Manual iteration, with per-document offset and raw text
using var stream = NdjsonParser.OpenStream(ndjson);
while (stream.MoveNext())
{
    Console.WriteLine(stream.CurrentIndex);
}

// RFC 7464 JSON text sequence or the newline-delimited fast path
using var sequence = NdjsonParser.OpenStream(jsonTextSequence, new NdjsonParserOptions
{
    StreamFormat = JsonStreamFormat.JsonTextSequence
});

// Divide NDJSON into independent, non-copying ranges for parallel parsing.
const int blockSize = 1 << 20;
for (int i = 0; (long)i * blockSize < ndjson.Length; i++)
{
    ReadOnlyMemory<byte> slice = NdjsonParser.SliceAt(ndjson, (byte)'\n', blockSize, i);
    if (!slice.IsEmpty)
    {
        // Parse each slice with its own parser, for example inside Parallel.For.
    }
}
```

See [NdjsonParser](NdjsonParser.md) for the full reference.
