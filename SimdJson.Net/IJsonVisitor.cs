namespace SimdJson;

/// <summary>
/// Receives every value of a document or value in document order, from
/// <see cref="JsonDocument.Visit{TVisitor}(ref TVisitor)"/> or
/// <see cref="JsonValue.Visit{TVisitor}(ref TVisitor)"/>.
/// </summary>
/// <remarks>
/// <para>
/// A visit walks the input once without creating <see cref="JsonValue"/>, <see cref="JsonArray"/>
/// or <see cref="JsonObject"/> handles, and crosses into native code once per batch of values rather
/// than several times per value. Every number is parsed and every string unescaped on the way, so it
/// suits converting a whole document into another representation. Implement it as a struct and pass
/// it by <see langword="ref"/> to avoid interface dispatch on every value.
/// </para>
/// <para>
/// The spans passed to <see cref="OnPropertyName"/> and <see cref="OnString"/> hold unescaped
/// UTF-8 and are valid only for the duration of the call.
/// </para>
/// <para>
/// The visit stops at the first error in the input and throws <see cref="SimdJsonException"/>.
/// The visitor may already have received the values before it. An exception thrown by the
/// visitor stops the visit and is rethrown to the caller.
/// </para>
/// </remarks>
public interface IJsonVisitor
{
    /// <summary>Called at <c>{</c>.</summary>
    void OnStartObject();

    /// <summary>Called at <c>}</c>, with the number of properties the object had.</summary>
    void OnEndObject(int propertyCount);

    /// <summary>Called at <c>[</c>.</summary>
    void OnStartArray();

    /// <summary>Called at <c>]</c>, with the number of elements the array had.</summary>
    void OnEndArray(int elementCount);

    /// <summary>Called with the unescaped UTF-8 name of each property, before its value.</summary>
    void OnPropertyName(ReadOnlySpan<byte> utf8Name);

    /// <summary>Called with the unescaped UTF-8 contents of a string value.</summary>
    void OnString(ReadOnlySpan<byte> utf8Value);

    /// <summary>Called for an integer that fits in a <see cref="long"/>.</summary>
    void OnInt64(long value);

    /// <summary>Called for a positive integer larger than <see cref="long.MaxValue"/>.</summary>
    void OnUInt64(ulong value);

    /// <summary>
    /// Called for a number with a fraction or an exponent. NaN and Infinity arrive here only when
    /// the parser's <see cref="SimdJsonParser.AllowNanInfinity"/> was set; otherwise they are an error.
    /// </summary>
    void OnDouble(double value);

    /// <summary>Called for <c>true</c> and <c>false</c>.</summary>
    void OnBoolean(bool value);

    /// <summary>Called for <c>null</c>.</summary>
    void OnNull();
}
