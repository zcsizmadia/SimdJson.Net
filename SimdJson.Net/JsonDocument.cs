using System.Text;
using System.Runtime.InteropServices;
using SimdJson.Internal;

namespace SimdJson;

/// <summary>
/// Owns a parsed simdjson On-Demand document.
/// Disposing releases the native memory and frees the owning <see cref="SimdJsonParser"/> for the
/// next parse. All child handles (<see cref="JsonValue"/>, <see cref="JsonArray"/>,
/// <see cref="JsonObject"/>) throw <see cref="ObjectDisposedException"/> after the document is disposed.
/// </summary>
public sealed class JsonDocument : IDisposable
{
    internal nint Handle;
    private readonly SimdJsonParser? _parser;
    private System.Buffers.MemoryHandle _pin;
    private readonly bool _pinned;
    private bool _disposed;

    internal JsonDocument(nint handle, SimdJsonParser? parser, bool allowNanInfinity = false,
        nuint maxDepth = DefaultMaxDepth)
    {
        Handle = handle;
        _parser = parser;
        AllowNanInfinity = parser?.AllowNanInfinity ?? allowNanInfinity;
        MaxDepth = parser?.CurrentMaxDepth ?? maxDepth;
    }

    internal bool AllowNanInfinity { get; }

    /// <summary>simdjson's default maximum nesting depth.</summary>
    internal const nuint DefaultMaxDepth = 1024;

    internal nuint MaxDepth { get; }

    /// <summary>
    /// Creates a document that borrows a caller-owned buffer. The pin is released on dispose;
    /// until then the buffer must not move or change.
    /// </summary>
    internal JsonDocument(nint handle, SimdJsonParser? parser, System.Buffers.MemoryHandle pin)
        : this(handle, parser)
    {
        _pin = pin;
        _pinned = true;
    }

    internal bool IsDisposed => _disposed;

    /// <summary>Gets the JSON type of the document root.</summary>
    public JsonValueKind ValueKind
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            SimdJsonException.ThrowIfError(NativeMethods.DocumentGetType(Handle, out var kind));
            return kind;
        }
    }

    /// <summary>Gets the root as a <see cref="JsonArray"/>. Throws if root is not an array.</summary>
    public JsonArray GetArray()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetArray(Handle, MaxDepth, out var h));
        return new JsonArray(h, this);
    }

    /// <summary>Gets the root as a <see cref="JsonObject"/>. Throws if root is not an object.</summary>
    public JsonObject GetObject()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetObject(Handle, MaxDepth, out var h));
        return new JsonObject(h, this);
    }

    /// <summary>Gets a field from the root object by key.</summary>
    public unsafe JsonValue GetField(string key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int maxBytes = Encoding.UTF8.GetMaxByteCount(key.Length) + 1;
        Span<byte> buf = maxBytes <= 256 ? stackalloc byte[maxBytes] : new byte[maxBytes];
        int len = Encoding.UTF8.GetBytes(key, buf);
        buf[len] = 0;
        fixed (byte* p = buf)
        {
            SimdJsonException.ThrowIfError(NativeMethods.DocumentGetFieldByKey(Handle, p, out var h));
            return new JsonValue(h, this);
        }
    }

    /// <summary>Gets a value at a JSON Pointer path (e.g. <c>"/items/0/name"</c>).</summary>
    public unsafe JsonValue AtPointer(string pointer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int maxBytes = Encoding.UTF8.GetMaxByteCount(pointer.Length) + 1;
        Span<byte> buf = maxBytes <= 256 ? stackalloc byte[maxBytes] : new byte[maxBytes];
        int len = Encoding.UTF8.GetBytes(pointer, buf);
        buf[len] = 0;
        fixed (byte* p = buf)
        {
            SimdJsonException.ThrowIfError(NativeMethods.DocumentAtPointer(Handle, p, out var h));
            return new JsonValue(h, this);
        }
    }

    /// <inheritdoc cref="GetField(string)"/>
    public JsonValue this[string key] => GetField(key);

    /// <summary>
    /// Tries to get a field from the root object by key.
    /// Returns <see langword="false"/> (and <see langword="null"/>) if the field does not exist.
    /// </summary>
    public bool TryGetField(string key, out JsonValue? value)
    {
        try { value = GetField(key); return true; }
        catch (SimdJsonException ex) when (SimdJsonException.IsLookupMiss(ex.ErrorCode)) { value = null; return false; }
    }

    /// <summary>
    /// Tries to get a value at a JSON Pointer path.
    /// Returns <see langword="false"/> (and <see langword="null"/>) if the path does not resolve.
    /// </summary>
    public bool TryAtPointer(string pointer, out JsonValue? value)
    {
        try { value = AtPointer(pointer); return true; }
        catch (SimdJsonException ex) when (SimdJsonException.IsLookupMiss(ex.ErrorCode)) { value = null; return false; }
    }

    /// <summary>Gets a value via a JSONPath expression (e.g. <c>"$.items[0].name"</c>).</summary>
    public unsafe JsonValue AtPath(string jsonPath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int maxBytes = Encoding.UTF8.GetMaxByteCount(jsonPath.Length) + 1;
        Span<byte> buf = maxBytes <= 256 ? stackalloc byte[maxBytes] : new byte[maxBytes];
        int len = Encoding.UTF8.GetBytes(jsonPath, buf);
        buf[len] = 0;
        fixed (byte* p = buf)
        {
            SimdJsonException.ThrowIfError(NativeMethods.DocumentAtPath(Handle, p, out var h));
            return new JsonValue(h, this);
        }
    }

    /// <summary>Tries to get a value via a JSONPath expression.</summary>
    public bool TryAtPath(string jsonPath, out JsonValue? value)
    {
        try { value = AtPath(jsonPath); return true; }
        catch (SimdJsonException ex) when (SimdJsonException.IsLookupMiss(ex.ErrorCode)) { value = null; return false; }
    }

    /// <summary>
    /// Searches forward from the current iterator position for a field with the given key
    /// (order-sensitive, does not rewind). Faster than <see cref="GetField"/> when fields
    /// are accessed in document order.
    /// </summary>
    public unsafe JsonValue FindField(string key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int maxBytes = Encoding.UTF8.GetMaxByteCount(key.Length) + 1;
        Span<byte> buf = maxBytes <= 256 ? stackalloc byte[maxBytes] : new byte[maxBytes];
        int len = Encoding.UTF8.GetBytes(key, buf);
        buf[len] = 0;
        fixed (byte* p = buf)
        {
            SimdJsonException.ThrowIfError(NativeMethods.DocumentFindField(Handle, p, out var h));
            return new JsonValue(h, this);
        }
    }

    /// <summary>
    /// Searches the document root for a field by key without requiring fields to be in order
    /// (may rewind). Equivalent to <c>document::find_field_unordered()</c>.
    /// </summary>
    public unsafe JsonValue FindFieldUnordered(string key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int maxBytes = Encoding.UTF8.GetMaxByteCount(key.Length) + 1;
        Span<byte> buf = maxBytes <= 256 ? stackalloc byte[maxBytes] : new byte[maxBytes];
        int len = Encoding.UTF8.GetBytes(key, buf);
        buf[len] = 0;
        fixed (byte* p = buf)
        {
            SimdJsonException.ThrowIfError(NativeMethods.DocumentFindFieldUnordered(Handle, p, out var h));
            return new JsonValue(h, this);
        }
    }

    /// <summary>Tries to find a field unordered; returns <see langword="false"/> if not found.</summary>
    public bool TryFindFieldUnordered(string key, out JsonValue? value)
    {
        try { value = FindFieldUnordered(key); return true; }
        catch (SimdJsonException ex) when (SimdJsonException.IsLookupMiss(ex.ErrorCode)) { value = null; return false; }
    }

    /// <summary>
    /// Rewinds the document iterator to the start, allowing the document to be re-read.
    /// Note: existing <see cref="JsonValue"/>, <see cref="JsonArray"/>, and
    /// <see cref="JsonObject"/> handles obtained before rewind become invalid.
    /// </summary>
    public void Rewind()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentRewind(Handle));
    }

    /// <summary>Returns the full raw JSON of the document root as a string.</summary>
    public unsafe string GetRawJson()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentRawJson(Handle, out byte* ptr, out nuint len));
        return Encoding.UTF8.GetString(ptr, (int)len);
    }

    /// <summary>Returns the full raw JSON of the document root as a <see cref="ReadOnlySpan{T}"/> without allocating a string.</summary>
    public unsafe ReadOnlySpan<byte> GetRawJsonSpan()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentRawJson(Handle, out byte* ptr, out nuint len));
        return new ReadOnlySpan<byte>(ptr, (int)len);
    }

    // ── Number helpers ────────────────────────────────────────────────────────

    // ── Scalar root getters ───────────────────────────────────────────────────

    /// <summary>Gets the document root as a <see cref="string"/>. Throws if root is not a JSON string.</summary>
    public unsafe string GetString()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetString(Handle, out byte* ptr, out nuint len));
        return Encoding.UTF8.GetString(ptr, (int)len);
    }

    /// <summary>
    /// Gets the document root as a <see cref="string"/>, replacing invalid UTF-8 sequences with U+FFFD.
    /// Throws if root is not a JSON string.
    /// </summary>
    public unsafe string GetString(bool allowReplacement)
    {
        if (!allowReplacement)
        {
            return GetString();
        }

        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetStringAllowReplacement(Handle, out byte* ptr, out nuint len));
        return Encoding.UTF8.GetString(ptr, (int)len);
    }

    /// <summary>Gets the document root as a UTF-8 byte span. Throws if root is not a JSON string.</summary>
    public unsafe ReadOnlySpan<byte> GetStringSpan()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetString(Handle, out byte* ptr, out nuint len));
        return new ReadOnlySpan<byte>(ptr, (int)len);
    }

    /// <summary>Gets the document root as a <see cref="bool"/>. Throws if root is not a boolean.</summary>
    public bool GetBool()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetBool(Handle, out int v));
        return v != 0;
    }

    /// <summary>Returns <see langword="true"/> if the document root is a JSON null.</summary>
    public bool IsNull()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentIsNull(Handle, out int v));
        return v != 0;
    }

    /// <summary>Gets the document root as a <see cref="double"/>. Throws if root is not a number.</summary>
    public double GetDouble()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetDouble(Handle, out double v));
        if (!AllowNanInfinity && !double.IsFinite(v)) SimdJsonException.Throw(-2);
        return v;
    }

    /// <summary>Gets the document root as a <see cref="float"/>, parsed directly from the JSON number. Throws if root is not a number or outside the float range.</summary>
    public float GetFloat()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetFloat(Handle, out float v));
        if (!AllowNanInfinity && !float.IsFinite(v)) SimdJsonException.Throw(-2);
        return v;
    }

    /// <summary>Gets the document root as an <see cref="sbyte"/>. Throws if it is not an integer or is outside the sbyte range.</summary>
    public sbyte GetSByte()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetInt8(Handle, out sbyte v));
        return v;
    }

    /// <summary>Gets the document root as a <see cref="byte"/>. Throws if it is not an unsigned integer or is outside the byte range.</summary>
    public byte GetByte()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetUInt8(Handle, out byte v));
        return v;
    }

    /// <summary>Gets the document root as a <see cref="short"/>. Throws if it is not an integer or is outside the short range.</summary>
    public short GetInt16()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetInt16(Handle, out short v));
        return v;
    }

    /// <summary>Gets the document root as a <see cref="ushort"/>. Throws if it is not an unsigned integer or is outside the ushort range.</summary>
    public ushort GetUInt16()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetUInt16(Handle, out ushort v));
        return v;
    }

    /// <summary>Gets the document root as a <see cref="long"/>. Throws if root is not an integer.</summary>
    public long GetInt64()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetInt64(Handle, out long v));
        return v;
    }

    /// <summary>Gets the document root as a <see cref="ulong"/>. Throws if root is not an unsigned integer.</summary>
    public ulong GetUInt64()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetUInt64(Handle, out ulong v));
        return v;
    }

    /// <summary>
    /// Gets the document root as an <see cref="int"/>.
    /// Throws if the root is not an integer, or if the value does not fit in an <see cref="int"/>.
    /// </summary>
    public int GetInt32()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetInt32(Handle, out int v));
        return v;
    }

    /// <summary>
    /// Gets the document root as a <see cref="uint"/>.
    /// Throws if the root is not an integer, or if the value does not fit in a <see cref="uint"/>.
    /// </summary>
    public uint GetUInt32()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetUInt32(Handle, out uint v));
        return v;
    }

    /// <summary>
    /// Returns <see langword="true"/> if the document has been fully consumed and nothing
    /// follows the root value.
    /// </summary>
    /// <remarks>
    /// Only meaningful after the root value has been read. simdjson validates the root container
    /// itself but does not otherwise report content after it, so input such as
    /// <c>[1,2] trailing</c> iterates cleanly; this is the check that catches it. Scalar roots
    /// report trailing content as <see cref="SimdJsonException"/> with code <c>-13</c> instead.
    /// </remarks>
    public bool AtEnd()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentAtEnd(Handle, out int v));
        return v != 0;
    }

    /// <summary>Parses the document root as a <see cref="double"/> from a quoted JSON string (e.g. <c>"3.14"</c>).</summary>
    public double GetDoubleInString()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetDoubleInString(Handle, out double v));
        if (!AllowNanInfinity && !double.IsFinite(v)) SimdJsonException.Throw(-2);
        return v;
    }

    /// <summary>Parses the document root as a <see cref="long"/> from a quoted JSON string (e.g. <c>"-42"</c>).</summary>
    public long GetInt64InString()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetInt64InString(Handle, out long v));
        return v;
    }

    /// <summary>Parses the document root as a <see cref="ulong"/> from a quoted JSON string.</summary>
    public ulong GetUInt64InString()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetUInt64InString(Handle, out ulong v));
        return v;
    }

    /// <summary>
    /// Returns the element at a zero-based <paramref name="index"/> when the document root is an array.
    /// Throws <see cref="SimdJsonException"/> if the root is not an array or the index is out of bounds.
    /// </summary>
    public JsonValue At(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentAt(Handle, (nuint)index, out nint h));
        return new JsonValue(h, this);
    }

    /// <summary>
    /// Returns the number of elements when the document root is an array (requires a full scan).
    /// </summary>
    public int CountElements()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentCountElements(Handle, out nuint n));
        return (int)n;
    }

    /// <summary>
    /// Returns the number of fields when the document root is an object (requires a full scan).
    /// </summary>
    public int CountFields()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentCountFields(Handle, out nuint n));
        return (int)n;
    }

    // ── Number helpers ────────────────────────────────────────────────────────

    /// <summary>Returns the number type of the document root. Only valid when the root is a number.</summary>
    public JsonNumberType GetNumberType()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetNumberType(Handle, out int t));
        return (JsonNumberType)t;
    }

    /// <summary>Returns <see langword="true"/> if the document root number is negative.</summary>
    public bool IsNegative()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentIsNegative(Handle, out int v));
        return v != 0;
    }

    /// <summary>Returns <see langword="true"/> if the document root number has no fractional part.</summary>
    public bool IsInteger()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentIsInteger(Handle, out int v));
        return v != 0;
    }

    /// <summary>
    /// Gets the full typed number from the document root in a single call.
    /// For <see cref="JsonNumberType.BigInteger"/> values, use <see cref="GetRawJsonToken"/> to retrieve the exact decimal token;
    /// big integers are not converted to a managed numeric type.
    /// </summary>
    public JsonNumber GetNumber()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetNumber(Handle, out var n));
        if (!AllowNanInfinity && (JsonNumberType)n.Type == JsonNumberType.FloatingPoint && !double.IsFinite(n.FloatingPoint)) SimdJsonException.Throw(-6);
        return new JsonNumber((JsonNumberType)n.Type, n.FloatingPoint, n.SignedInteger, n.UnsignedInteger);
    }

    /// <summary>Returns the raw JSON token for the document root (e.g. the literal number or string token).</summary>
    public unsafe string GetRawJsonToken()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentRawJsonToken(Handle, out byte* ptr, out nuint len));
        return Encoding.UTF8.GetString(ptr, (int)len);
    }

    /// <summary>Returns the raw JSON token as a UTF-8 byte span (zero-copy).</summary>
    public unsafe ReadOnlySpan<byte> GetRawJsonTokenSpan()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentRawJsonToken(Handle, out byte* ptr, out nuint len));
        return new ReadOnlySpan<byte>(ptr, (int)len);
    }

    // ── Type predicates ───────────────────────────────────────────────────────

    /// <summary>
    /// Returns <see langword="true"/> if the document root is a scalar value (not array or object).
    /// </summary>
    public bool IsScalar()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentIsScalar(Handle, out int v));
        return v != 0;
    }

    /// <summary>Returns <see langword="true"/> if the document root is a JSON string.</summary>
    public bool IsString()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentIsString(Handle, out int v));
        return v != 0;
    }

    // ── Document root as generic value ────────────────────────────────────────

    /// <summary>
    /// Returns the document root as a <see cref="JsonValue"/>.
    /// Only valid when the root is an array or object.
    /// Throws <see cref="SimdJsonException"/> if the root is a scalar (number, string, bool, null);
    /// use the scalar getters such as <see cref="GetInt64"/> or <see cref="GetString()"/> instead.
    /// </summary>
    public JsonValue GetValue()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetValue(Handle, out nint h));
        return new JsonValue(h, this);
    }

    // ── Wobbly / WTF-8 string ─────────────────────────────────────────────────

    /// <summary>
    /// Returns the document root as a string allowing lone Unicode surrogates (WTF-8).
    /// Only valid when the root is a JSON string value.
    /// </summary>
    public unsafe ReadOnlySpan<byte> GetWobblyStringSpan()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentGetWobblyString(Handle, out byte* ptr, out nuint len));
        return new ReadOnlySpan<byte>(ptr, (int)len);
    }

    // ── Parse location / depth ────────────────────────────────────────────────

    /// <summary>
    /// Returns the current parse position as a byte offset from the start of the JSON buffer.
    /// Useful for error messages ("error at byte N").
    /// </summary>
    public nuint CurrentOffset()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentCurrentOffset(Handle, out nuint offset));
        return offset;
    }

    /// <summary>Returns the current JSON nesting depth (0 = root level).</summary>
    public int CurrentDepth()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentCurrentDepth(Handle, out int depth));
        return depth;
    }

    // ── Wildcard path iteration ───────────────────────────────────────────────

    /// <summary>
    /// Iterates over all values in the document root that match the given JSONPath expression
    /// with wildcard support (e.g. <c>"$[*]"</c>, <c>"$.items[*].name"</c>) and invokes
    /// <paramref name="callback"/> for each match. The document is rewound before iteration.
    /// </summary>
    /// <remarks>
    /// The <see cref="JsonValue"/> passed to <paramref name="callback"/> is borrowed —
    /// it is valid only for the duration of the callback invocation and must not be disposed
    /// or stored for use after the callback returns. An exception thrown by the callback stops
    /// the iteration and is rethrown to the caller.
    /// </remarks>
    public unsafe void ForEachAtPath(string path, Action<JsonValue> callback)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(callback);
        int maxBytes = Encoding.UTF8.GetMaxByteCount(path.Length);
        Span<byte> buf = maxBytes <= 256 ? stackalloc byte[maxBytes] : new byte[maxBytes];
        int len = Encoding.UTF8.GetBytes(path, buf);
        var context = new JsonValue.WildcardContext(callback, this);
        var gcHandle = GCHandle.Alloc(context);
        try
        {
            int err;
            fixed (byte* p = buf)
            {
                err = NativeMethods.DocumentForEachAtPath(
                    Handle, p, (nuint)len, JsonValue.s_wildcardTrampolinePtr, GCHandle.ToIntPtr(gcHandle));
            }
            context.Rethrow();
            SimdJsonException.ThrowIfError(err);
        }
        finally { gcHandle.Free(); }
    }

    // ── Validation and visiting ───────────────────────────────────────────────

    /// <summary>
    /// Checks the whole document without materializing it: structure, every string and number,
    /// <c>true</c>/<c>false</c>/<c>null</c>, nesting depth, and that nothing follows the root.
    /// On-Demand parsing is lazy, so <c>Parse</c> alone does not find errors in values that are
    /// never read.
    /// </summary>
    /// <remarks>
    /// The document is rewound before and after, so it can be read normally once validated.
    /// Values, arrays and objects taken from it earlier become invalid, as with <see cref="Rewind"/>.
    /// NaN and Infinity are errors unless the parser's <see cref="SimdJsonParser.AllowNanInfinity"/>
    /// was set.
    /// </remarks>
    /// <exception cref="SimdJsonException">The document is invalid; the error is the first one found.</exception>
    public void Validate()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        SimdJsonException.ThrowIfError(NativeMethods.DocumentValidate(Handle, AllowNanInfinity ? 1 : 0));
    }

    /// <summary>
    /// Walks the whole document once and calls <paramref name="visitor"/> for every value, in
    /// document order. See <see cref="IJsonVisitor"/>.
    /// </summary>
    /// <remarks>
    /// The walk creates no values, arrays or objects. The document is rewound before and after, so
    /// handles taken from it earlier become invalid. A struct visitor's state is preserved across
    /// the call.
    /// </remarks>
    /// <exception cref="SimdJsonException">
    /// The document is invalid. The visitor may already have seen the values before the error.
    /// </exception>
    public void Visit<TVisitor>(ref TVisitor visitor) where TVisitor : IJsonVisitor
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        VisitContext.Run(ref visitor, Handle, isDocument: true, AllowNanInfinity);
    }

    /// <inheritdoc cref="Visit{TVisitor}(ref TVisitor)"/>
    public void Visit(IJsonVisitor visitor) => Visit(ref visitor);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        NativeMethods.DestroyDocument(Handle);
        Handle = 0;

        // Release the caller's buffer only after the native document is gone, since it was
        // reading directly out of it.
        if (_pinned)
        {
            _pin.Dispose();
        }

        _parser?.OnDocumentDisposed(this);
    }
}
