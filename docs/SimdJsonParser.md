# `SimdJsonParser`

The main entry point for parsing JSON. One instance per thread; not thread-safe.

## Thread-local shared instance

```csharp
using var doc = SimdJsonParser.Shared.Parse("""{"name":"Alice"}""");
```

`SimdJsonParser.Shared` is a thread-local instance that is never disposed. Use it when you do not need to control the parser lifetime manually.

> **One document at a time**: a single `SimdJsonParser` can only have one live `JsonDocument`. Dispose the document before calling `Parse` again on the same instance. See [Design Notes](DesignNotes.md) for details.

## Constructors

| Signature | Description |
|-----------|-------------|
| `new SimdJsonParser()` | Create a new parser with the default capacity |
| `new SimdJsonParser(nuint maxCapacity)` | Create a parser with a custom document size cap |

## Parsing

| Member | Description |
|--------|-------------|
| `Parse(ReadOnlySpan<byte>)` | Parse UTF-8 bytes directly, with no transcoding. The bytes are copied into a buffer the document owns; see `ParseInPlace` to avoid that copy |
| `Parse(string)` | Parse a .NET string (UTF-8 transcoding via stack or `ArrayPool`) |
| `ParseAllowIncompleteJson(ReadOnlySpan<byte>)` | Parse a potentially truncated UTF-8 document (experimental) |
| `ParseAllowIncompleteJson(string)` | Parse a potentially truncated string (experimental) |
| `ParseAsync(string, CancellationToken)` | Parse a string on the thread pool |
| `ParseAsync(Stream, CancellationToken)` | Read a stream then parse |

All `Parse` methods return a `JsonDocument` that **must be disposed**.

## Properties

| Member | Description |
|--------|-------------|
| `Capacity` | Current internal buffer size in bytes; `0` before the first parse |
| `MaxCapacity` *(get/set)* | Maximum allowed document size in bytes |
| `MaxDepth` | Maximum JSON nesting depth (default 1024); opening a container this deep throws `-12`. Set it with `Allocate` |
| `AllowNanInfinity` *(get/set)* | Accept `NaN`, `Infinity` and `-Infinity` as numbers; default `false`. See [Numbers](Numbers.md#nan-and-infinity) |
| `Allocate(nuint capacity, nuint maxDepth = 1024)` | Pre-allocates buffers for a document size and nesting depth |

### `ParseInPlace`

`Parse` copies the input into memory the document owns, so the caller's buffer is free the moment the call returns. `ParseInPlace` skips that copy and reads straight out of your buffer.

| Member | Description |
|--------|-------------|
| `ParseInPlace(ReadOnlyMemory<byte> buffer, int jsonLength)` | Parse without copying; the document borrows the buffer |
| `RequiredPadding` | Readable bytes the buffer must have past the JSON |

The buffer must be at least `jsonLength + RequiredPadding` bytes. simdjson reads into that slack, though the contents are ignored. Undersized buffers are rejected with `ArgumentOutOfRangeException` before any native call.

```csharp
byte[] rented = ArrayPool<byte>.Shared.Rent(jsonLength + SimdJsonParser.RequiredPadding);
try
{
    ReadIntoBuffer(rented, jsonLength);
    using var doc = parser.ParseInPlace(rented, jsonLength);
    // ... read the document here ...
}
finally
{
    ArrayPool<byte>.Shared.Return(rented); // only after the document is disposed
}
```

**The buffer must stay unchanged until the document is disposed.** It is pinned for that whole time. Writing to it, returning it to a pool, or reusing it while the document is alive produces wrong answers rather than an exception, because the document is still reading those bytes. That is a real trade: prefer `Parse` unless a profile shows the copy matters.

### `Allocate`

Calling `Allocate` up front avoids the reallocation that the first large parse would otherwise trigger, which is worth doing when you know the working document size in advance.

It also sets `MaxDepth` (default 1024). The root counts as depth 1. Opening an object or array at depth `MaxDepth` or deeper with `GetArray`/`GetObject` throws error `-12`, and so does a JSONPath wildcard that walks past it. simdjson itself only checks depth in development builds, so the wrapper enforces it when a container is opened. Containers that are skipped rather than opened are not checked, so bound untrusted input by size as well, with `capacity` and `MaxCapacity`.

`Allocate` throws `InvalidOperationException` while a document from the parser is alive, because reallocating would free the buffers that document reads from. simdjson only reallocates when the capacity or depth grows: once the parser has buffers of at least `capacity` bytes, a smaller `maxDepth` leaves `MaxDepth` unchanged. Use a new parser to lower it.

```csharp
using var parser = new SimdJsonParser();
parser.Allocate(capacity: 4 * 1024 * 1024, maxDepth: 64);
```

## Static utilities

| Member | Description |
|--------|-------------|
| `GetVersion()` | Returns the simdjson version string (e.g. `"5.5.0"`) |
| `ActiveImplementation` | Name of the SIMD kernel selected for this machine |
| `Minify(string)` | Remove all insignificant whitespace; returns a `string` |
| `MinifyUtf8(ReadOnlySpan<byte>)` | Minify UTF-8 JSON bytes; returns `byte[]` |
| `StripComments(string)` | Replace `//` and `/* */` comments and trailing commas (JSONC) with spaces; returns a `string`. Throws `-15` if a block comment is not closed |
| `StripCommentsUtf8(ReadOnlySpan<byte>)` | As `StripComments` for UTF-8 bytes; returns a `byte[]` of the same length, so byte offsets do not change |
| `StripCommentsInPlace(Span<byte>)` | As `StripCommentsUtf8`, but overwrites the buffer instead of allocating; use it before `ParseInPlace`, passing only the JSON and not the padding |
| `ValidateUtf8(ReadOnlySpan<byte>)` | Returns `true` if the bytes are valid UTF-8 |
| `ValidateUtf8(string)` | UTF-8 validation for a .NET string |

### `ActiveImplementation`

simdjson picks a kernel at runtime from the CPU it detects, so the same binary behaves differently on different hardware. This property reports which one is in use, for example `haswell`, `icelake`, `westmere`, `arm64` or `fallback`.

Quote it in bug reports about unexpected performance or platform-specific results. A value of `fallback` means no SIMD kernel matched and the scalar path is running, which is the usual explanation for disappointing throughput.

```csharp
Console.WriteLine(SimdJsonParser.ActiveImplementation); // e.g. "haswell"
```

## Examples

```csharp
// Thread-local shared parser
using var doc = SimdJsonParser.Shared.Parse("""{"x":1}""");

// Dedicated parser with capacity limit (10 MB)
using var parser = new SimdJsonParser(10 * 1024 * 1024);
using var doc2 = parser.Parse(jsonBytes);

// Async from stream
await using var file = File.OpenRead("data.json");
using var doc3 = await parser.ParseAsync(file, cancellationToken);

// Utilities
string mini = SimdJsonParser.Minify("""{ "a" : 1 , "b" : 2 }"""); // {"a":1,"b":2}
string json = SimdJsonParser.StripComments("""{ "a": 1, /* note */ }"""); // comment and last comma become spaces
bool ok      = SimdJsonParser.ValidateUtf8(someBytes);
string ver   = SimdJsonParser.GetVersion();  // "5.5.0"
```

---

← [API Reference](API.md)
