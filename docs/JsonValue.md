# `JsonValue` *(IDisposable)*

Represents a JSON value at a specific position in an On-Demand document. Can be a scalar (string, number, bool, null) or a container (array, object).

> **Always dispose**: every `JsonValue` holds a native handle. Use `using var v = ...`.

## Type inspection

| Member | Description |
|--------|-------------|
| `ValueKind` | [`JsonValueKind`](Types.md#jsonvaluekind) of this value |
| `IsScalar()` | `true` if this value is not an array or object |
| `IsString()` | `true` if this value is a JSON string |
| `IsNull()` | `true` if the value is JSON `null` |

## Scalar getters

| Member | Description |
|--------|-------------|
| `GetString()` | As a managed `string` |
| `GetString(bool allowReplacement)` | As a managed `string`; `allowReplacement: true` replaces lone surrogates with U+FFFD |
| `GetStringSpan()` | As `ReadOnlySpan<byte>` — zero allocation |
| `GetStringSpan(bool allowReplacement)` | Zero-allocation span with optional lone-surrogate replacement |
| `GetDouble()` | As `double` |
| `GetFloat()` | As `float`, parsed directly from the JSON number to single precision |
| `GetDecimal()` | As `decimal`, parsed from the raw token so precision beyond `double` is kept |
| `GetInt64()` | As `long` |
| `GetUInt64()` | As `ulong` |
| `GetInt32()` | As `int` (throws if not int32 or overflows) |
| `GetUInt32()` | As `uint` (throws if not uint32 or overflows) |
| `GetSByte()` | As `sbyte` (throws if not int8 or overflows) |
| `GetByte()` | As `byte` (throws if not uint8 or overflows) |
| `GetInt16()` | As `short` (throws if not int16 or overflows) |
| `GetUInt16()` | As `ushort` (throws if not uint16 or overflows) |
| `GetBool()` | As `bool` |

## Container access

| Member | Description |
|--------|-------------|
| `GetArray()` | As [`JsonArray`](JsonArray.md) (throws if not an array; `-12` if nested `MaxDepth` deep) |
| `GetObject()` | As [`JsonObject`](JsonObject.md) (throws if not an object; `-12` if nested `MaxDepth` deep) |

## Field / pointer lookup *(value must be an object)*

| Member | Description |
|--------|-------------|
| `GetField(string)` / `this[string]` | Field by name — order-insensitive |
| `FindField(string)` | Order-sensitive forward-search field lookup |
| `FindFieldUnordered(string)` | Order-insensitive lookup; may rewind |
| `TryFindFieldUnordered(string, out JsonValue?)` | Non-throwing `FindFieldUnordered` |
| `AtPointer(string)` | JSON Pointer from this value |
| `AtPath(string)` | JSONPath from this value. `"$"` alone returns this value |
| `TryAtPointer(string, out JsonValue?)` | Non-throwing `AtPointer` |
| `TryAtPath(string, out JsonValue?)` | Non-throwing `AtPath` |

## Number inspection

Prefer `GetNumber()` when you need both the type and the value in one call.

| Member | Description |
|--------|-------------|
| `GetNumberType()` | [`JsonNumberType`](Numbers.md#jsonnumbertype) sub-type |
| `IsNegative()` | `true` if the number is negative |
| `IsInteger()` | `true` if the number has no fractional part |
| `GetNumber()` | Full typed number as [`JsonNumber`](Numbers.md#jsonnumber) struct |

When the type is `BigInteger`, use `GetRawJsonToken()` to preserve the exact decimal digits. With simdjson 5 this includes positive integer values from `2^64` through `10^20 - 1`. The value is not converted to `System.Numerics.BigInteger`; see [Numbers.md](Numbers.md) for details.

## Numbers in strings

For JSON APIs that encode numbers as quoted strings (e.g. `"price": "9.99"`).

| Member | Description |
|--------|-------------|
| `GetDoubleInString()` | Parse `double` from a quoted number |
| `GetInt64InString()` | Parse `long` from a quoted number |
| `GetUInt64InString()` | Parse `ulong` from a quoted number |
| `TryGetDoubleInString(out double)` | Non-throwing `GetDoubleInString` |
| `TryGetInt64InString(out long)` | Non-throwing `GetInt64InString` |
| `TryGetUInt64InString(out ulong)` | Non-throwing `GetUInt64InString` |

## Raw JSON & diagnostics

| Member | Description |
|--------|-------------|
| `GetRawJsonToken()` | Raw token text as a `string` (includes quotes for strings) |
| `GetRawJsonTokenSpan()` | Raw token as `ReadOnlySpan<byte>` — zero allocation |
| `GetRawJson()` | Full raw JSON including nested objects/arrays |
| `GetRawJsonString()` | Raw escaped bytes of a string value as a `string`, no surrounding quotes |
| `GetRawJsonStringSpan()` | Same as above as `ReadOnlySpan<byte>` — zero allocation |
| `GetWobblyStringSpan()` | String as WTF-8 bytes (allows lone surrogates) |
| `CurrentOffset(JsonDocument)` | Byte offset of current parse position in the document |
| `CurrentDepth()` | Current JSON nesting depth (`0` = root level) |

## Non-throwing getters

Each returns `false` instead of throwing when the value is not of the requested type. They do **not** absorb unrelated failures; see [Types.md](Types.md#what-false-means-and-what-it-does-not) for exactly which error codes are treated as "no".

| Member | Description |
|--------|-------------|
| `TryGetString(out string)` | Non-throwing `GetString` |
| `TryGetInt64(out long)` | Non-throwing `GetInt64` |
| `TryGetUInt64(out ulong)` | Non-throwing `GetUInt64` |
| `TryGetInt32(out int)` | Non-throwing `GetInt32`; also `false` on overflow |
| `TryGetUInt32(out uint)` | Non-throwing `GetUInt32`; also `false` on overflow |
| `TryGetSByte(out sbyte)` | Non-throwing `GetSByte`; also `false` on overflow |
| `TryGetByte(out byte)` | Non-throwing `GetByte`; also `false` on overflow |
| `TryGetInt16(out short)` | Non-throwing `GetInt16`; also `false` on overflow |
| `TryGetUInt16(out ushort)` | Non-throwing `GetUInt16`; also `false` on overflow |
| `TryGetDouble(out double)` | Non-throwing `GetDouble` |
| `TryGetFloat(out float)` | Non-throwing `GetFloat` |
| `TryGetBool(out bool)` | Non-throwing `GetBool` |
| `TryGetArray(out JsonArray?)` | Non-throwing `GetArray` |
| `TryGetObject(out JsonObject?)` | Non-throwing `GetObject` |

## Counting

| Member | Description |
|--------|-------------|
| `CountElements()` | Number of elements when this value is an array (full scan, exhausts iterator) |
| `CountFields()` | Number of fields when this value is an object (full scan, exhausts iterator) |

## Visiting

| Member | Description |
|--------|-------------|
| `Visit<TVisitor>(ref TVisitor)` / `Visit(IJsonVisitor)` | Walk this value and everything in it, calling the visitor for every value. The value must not have been read; the walk does not consume it. See [Visiting.md](Visiting.md) |

## Wildcard path iteration

| Member | Description |
|--------|-------------|
| `ForEachAtPath(string path, Action<JsonValue> callback)` | Invoke `callback` for each value matching a JSONPath wildcard expression (e.g. `"$[*]"`, `"$.items[*].name"`, `"$.*"`) starting from this value (must be an array or object). The `JsonValue` passed to the callback is **borrowed** — valid only during the callback, must not be disposed or stored. |

## Examples

```csharp
using var doc = SimdJsonParser.Shared.Parse("""{"tag":"hot","price":9.99,"count":42}""");

// Scalar reads
using var tag   = doc.GetField("tag");
using var price = doc.GetField("price");
using var count = doc.GetField("count");

Console.WriteLine(tag.GetString());          // hot
Console.WriteLine(price.GetDouble());        // 9.99
Console.WriteLine(count.GetInt64());         // 42

// Zero-allocation span comparison
ReadOnlySpan<byte> expected = "hot"u8;
Console.WriteLine(tag.GetStringSpan().SequenceEqual(expected)); // True

// Number type dispatch
using var n = doc.GetField("price");
switch (n.GetNumberType())
{
    case JsonNumberType.FloatingPoint: Console.WriteLine(n.GetDouble()); break;
    case JsonNumberType.SignedInteger: Console.WriteLine(n.GetInt64());  break;
}

// Quoted number
using var doc2 = SimdJsonParser.Shared.Parse("""{"amount":"3.14"}""");
using var amt  = doc2.GetField("amount");
double d = amt.GetDoubleInString(); // 3.14

// Nested access
using var doc3 = SimdJsonParser.Shared.Parse("""{"a":{"b":{"c":99}}}""");
using var c    = doc3["a"]["b"]["c"];
Console.WriteLine(c.GetInt64()); // 99
```

---

← [API Reference](API.md)
