# `JsonDocument` *(IDisposable)*

The root result of a `SimdJsonParser.Parse` call. Holds a native handle to the parsed document and an On-Demand iterator positioned at the root.

> **Always dispose**: every `JsonDocument` holds a native handle. Use `using var doc = ...`.

## Type inspection

| Member | Description |
|--------|-------------|
| `ValueKind` | `JsonValueKind` of the document root |
| `IsScalar()` | `true` if the root is not an array or object |
| `IsString()` | `true` if the root is a JSON string |
| `AtEnd()` | `true` if nothing follows the root value; see below |

### Detecting trailing content

simdjson validates the root container but does not report content after it, so `[1,2] trailing` iterates without complaint. `AtEnd()` is the check that catches this, and it is meaningful only after the root value has been fully consumed.

```csharp
using var doc = parser.Parse(untrusted);
using (var arr = doc.GetArray())
{
    foreach (var item in arr) { /* ... */ item.Dispose(); }
}
if (!doc.AtEnd())
{
    throw new InvalidDataException("Trailing content after the root array.");
}
```

Scalar roots are different: simdjson reports trailing content there itself, as `SimdJsonException` with code `-13`.

## Root access

| Member | Description |
|--------|-------------|
| `GetArray()` | Root as [`JsonArray`](JsonArray.md) (throws if root is not an array) |
| `GetObject()` | Root as [`JsonObject`](JsonObject.md) (throws if root is not an object) |
| `GetValue()` | Root as [`JsonValue`](JsonValue.md) (array/object roots only; throws on scalar roots) |

## Field / pointer lookup *(root must be an object)*

| Member | Description |
|--------|-------------|
| `GetField(string)` / `this[string]` | Field by name — order-insensitive |
| `FindField(string)` | Order-sensitive forward-search field lookup |
| `FindFieldUnordered(string)` | Order-insensitive lookup; may rewind |
| `TryFindFieldUnordered(string, out JsonValue?)` | Non-throwing `FindFieldUnordered` |
| `AtPointer(string)` | RFC 6901 JSON Pointer (e.g. `"/items/0/name"`) |
| `AtPath(string)` | JSONPath expression (e.g. `"$.items[0].name"`, `"$['items'][0]"`). `"$"` alone selects the root |
| `TryGetField(string, out JsonValue?)` | Non-throwing `GetField` |
| `TryAtPointer(string, out JsonValue?)` | Non-throwing `AtPointer` |
| `TryAtPath(string, out JsonValue?)` | Non-throwing `AtPath` |

All lookup methods return a `JsonValue` that **must be disposed**.

## Iterator control

| Member | Description |
|--------|-------------|
| `Rewind()` | Reset the document iterator to the beginning |

Call `Rewind()` when you need to access the document more than once (e.g. read one field, then re-iterate from the start).

## Raw JSON & diagnostics

| Member | Description |
|--------|-------------|
| `GetRawJson()` | Full raw JSON of the document root as a `string` |
| `GetRawJsonSpan()` | Full raw JSON as a zero-allocation `ReadOnlySpan<byte>` |
| `GetWobblyStringSpan()` | Root string as WTF-8 `ReadOnlySpan<byte>` (allows lone surrogates) |
| `CurrentOffset()` | Byte offset of the current parse position from the document start |
| `CurrentDepth()` | Current JSON nesting depth (`0` = root level) |

## Root scalar getters

Use when the JSON document root is a bare scalar value (e.g. `"hello"`, `42`, `true`, `null`).

| Member | Description |
|--------|-------------|
| `GetString()` | Root as `string` (rejects lone surrogates) |
| `GetString(bool allowReplacement)` | Root as `string`; `allowReplacement: true` replaces lone surrogates with U+FFFD |
| `GetStringSpan()` | Root as UTF-8 `ReadOnlySpan<byte>`, zero-allocation |
| `GetBool()` | Root as `bool` |
| `IsNull()` | `true` when the root is `null` |
| `GetDouble()` | Root as `double` |
| `GetFloat()` | Root as `float`, parsed directly from the JSON number to single precision |
| `GetInt64()` | Root as `long` |
| `GetUInt64()` | Root as `ulong` |
| `GetInt32()` | Root as `int`; throws error `-10` if the value does not fit |
| `GetUInt32()` | Root as `uint`; throws error `-10` if the value does not fit |
| `GetSByte()` | Root as `sbyte`; throws error `-10` if outside [-128, 127] |
| `GetByte()` | Root as `byte`; throws error `-10` if outside [0, 255] |
| `GetInt16()` | Root as `short`; throws error `-10` if outside [-32768, 32767] |
| `GetUInt16()` | Root as `ushort`; throws error `-10` if outside [0, 65535] |
| `GetDoubleInString()` | Parse a `double` out of a root JSON string (e.g. `"3.14"`) |
| `GetInt64InString()` | Parse a `long` out of a root JSON string (e.g. `"-99"`) |
| `GetUInt64InString()` | Parse a `ulong` out of a root JSON string (e.g. `"100"`) |
| `At(int index)` | Element at 0-based `index` when root is an array — returns a `JsonValue` that must be disposed |

## Root number inspection and raw token

Available when the document root is a number. See [Numbers.md](Numbers.md) for `JsonNumber`.

| Member | Description |
|--------|-------------|
| `GetNumberType()` | `JsonNumberType` of the root number |
| `GetNumber()` | Type and value in one call, as a `JsonNumber` |
| `IsNegative()` | `true` if the root number is negative |
| `IsInteger()` | `true` if the root number has no fractional part |
| `GetRawJsonToken()` | Raw token text of the root as a `string` |
| `GetRawJsonTokenSpan()` | Raw token as a `ReadOnlySpan<byte>` — zero allocation |

For a root whose `GetNumberType()` is `BigInteger`, use `GetRawJsonToken()` to preserve the exact decimal digits. This includes positive values from `2^64` through `10^20 - 1` when using simdjson 5. The library does not materialize these values as `System.Numerics.BigInteger`.

## Counting

| Member | Description |
|--------|-------------|
| `CountElements()` | Number of elements when root is an array (full scan, exhausts iterator) |
| `CountFields()` | Number of fields when root is an object (full scan, exhausts iterator) |

> After calling `CountElements`/`CountFields` the iterator is exhausted. Call `Rewind()` to reset.

## Validation and visiting

| Member | Description |
|--------|-------------|
| `Validate()` | Check the whole document (structure, strings, numbers, depth, trailing content) without materializing it. Rewinds before and after |
| `Visit<TVisitor>(ref TVisitor)` / `Visit(IJsonVisitor)` | Walk the whole document once, calling the visitor for every value. Rewinds before and after |

See [Visiting.md](Visiting.md).

## Wildcard path iteration

| Member | Description |
|--------|-------------|
| `ForEachAtPath(string path, Action<JsonValue> callback)` | Invoke `callback` for each value matching a JSONPath wildcard expression. The document is rewound automatically before iteration. The `JsonValue` passed to the callback is **borrowed** — valid only during the callback, must not be disposed or stored. |

Supported path patterns:

| Pattern | Matches |
|---------|---------|
| `$` | The root itself, once |
| `$[*]` | Every element of the root array |
| `$.*` | Every field value of the root object |
| `$.items[*]` | Every element of the `items` array |
| `$.items[*].name` | The `name` field of every element in `items` |

## Examples

```csharp
using var doc = SimdJsonParser.Shared.Parse("""{"name":"Alice","age":30}""");

// Access root as object fields
using var name = doc.GetField("name");
Console.WriteLine(name.GetString()); // Alice

// JSON Pointer
using var val = doc.AtPointer("/address/city");

// Iterate root object fields
using var obj = doc.GetObject();
foreach (var prop in obj)
{
    Console.WriteLine($"{prop.Name}: {prop.Value.ValueKind}");
    prop.Value.Dispose();
}

// Parse a JSON array at root
using var arrDoc = SimdJsonParser.Shared.Parse("[1,2,3]");
using var arr = arrDoc.GetArray();
foreach (var item in arr)
{
    Console.WriteLine(item.GetInt64());
    item.Dispose();
}

// Rewind and read again
doc.Rewind();
using var name2 = doc.GetField("name");
```

---

← [API Reference](API.md)
