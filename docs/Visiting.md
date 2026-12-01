# Validating and visiting

On-Demand parsing is lazy: `Parse` indexes the input, but a value is only checked when it is read. Two methods walk a whole document in one pass without creating `JsonValue`, `JsonArray` or `JsonObject` handles.

| Member | Description |
|--------|-------------|
| `JsonDocument.Validate()` | Checks the whole document. Throws `SimdJsonException` with the first error found |
| `JsonDocument.Visit<TVisitor>(ref TVisitor)` / `Visit(IJsonVisitor)` | Calls the visitor for every value, in document order |
| `JsonValue.Visit<TVisitor>(ref TVisitor)` / `Visit(IJsonVisitor)` | The same for one value and everything in it |

## `Validate()`

```csharp
using var doc = parser.Parse("""{"a":1,"b":[1,2,tru]}""");  // succeeds: "b" has not been read
doc.Validate();                                             // throws SimdJsonException (-6)
```

It checks the structure, every string (escapes included), every number, `true`/`false`/`null`, the nesting depth against the parser's `MaxDepth` (`-12`), and that nothing follows the root (`-13`). The document is rewound before and after, so a validated document can then be read normally. Values, arrays and objects taken from it before the call become invalid, as with `Rewind()`.

NaN and Infinity are errors (`-6`) unless the parser's `AllowNanInfinity` was set.

## `Visit`

Implement `IJsonVisitor`:

| Method | Called for |
|--------|------------|
| `OnStartObject()` / `OnEndObject(int propertyCount)` | `{` and `}` |
| `OnStartArray()` / `OnEndArray(int elementCount)` | `[` and `]` |
| `OnPropertyName(ReadOnlySpan<byte> utf8Name)` | each property name, before its value |
| `OnString(ReadOnlySpan<byte> utf8Value)` | string values |
| `OnInt64(long)` | integers that fit in a `long` |
| `OnUInt64(ulong)` | positive integers above `long.MaxValue` |
| `OnDouble(double)` | numbers with a fraction or an exponent (and NaN/Infinity when allowed) |
| `OnBoolean(bool)` / `OnNull()` | `true`, `false`, `null` |

Names and strings arrive unescaped, as UTF-8. **The spans are valid only during the call**: copy what you keep.

```csharp
struct Summer : IJsonVisitor
{
    public long Sum;
    public int Strings;

    public void OnInt64(long value) => Sum += value;
    public void OnString(ReadOnlySpan<byte> utf8Value) => Strings++;
    public void OnStartObject() { }
    public void OnEndObject(int propertyCount) { }
    public void OnStartArray() { }
    public void OnEndArray(int elementCount) { }
    public void OnPropertyName(ReadOnlySpan<byte> utf8Name) { }
    public void OnUInt64(ulong value) { }
    public void OnDouble(double value) { }
    public void OnBoolean(bool value) { }
    public void OnNull() { }
}

using var doc = parser.Parse("""[{"n":1,"s":"a"},{"n":2,"s":"b"}]""");
var summer = new Summer();
doc.Visit(ref summer);          // summer.Sum == 3, summer.Strings == 2
```

A struct passed by `ref` keeps its state and avoids an interface call per value. A class can be passed directly with `Visit(IJsonVisitor)`.

### Rules

- **Errors**: invalid input throws `SimdJsonException` with the same codes as `Validate()`. The visitor may already have seen the values before the error, so discard what it built.
- **Exceptions from the visitor** stop the walk and are rethrown unchanged. The document stays usable.
- **Document visits** rewind the document before and after, like `Validate()`.
- **Value visits** need a value that has not been read (`-7` otherwise). They do not consume it: afterwards, read it or move on to the next field or element. Depth counts from the document root.
- **Stream documents** from `NdjsonParser.OpenStream` can be visited and validated; the next document is not trailing content.

### Cost

The native side collects values in batches and crosses into managed code once per batch, not once per value. Every number is parsed and every string unescaped, which a plain `Utf8JsonReader.Read()` loop does not do. In the repository's full-traversal benchmark, a counting visitor runs at about the speed of that loop, and `Validate()` in about 0.7 of its time on medium and large inputs.
