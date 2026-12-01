using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace SimdJson.Internal;

/// <summary>Mirrors <c>SimdJsonVisitToken</c> in simdjson_native.h.</summary>
[StructLayout(LayoutKind.Explicit, Size = 16)]
internal unsafe struct VisitToken
{
    internal const int StartObject = 1;
    internal const int EndObject = 2;
    internal const int StartArray = 3;
    internal const int EndArray = 4;
    internal const int PropertyName = 5;
    internal const int String = 6;
    internal const int Int64 = 7;
    internal const int UInt64 = 8;
    internal const int Double = 9;
    internal const int True = 10;
    internal const int False = 11;
    internal const int Null = 12;

    [FieldOffset(0)] internal int Kind;
    [FieldOffset(4)] internal uint Length;
    [FieldOffset(8)] internal long Int64Value;
    [FieldOffset(8)] internal ulong UInt64Value;
    [FieldOffset(8)] internal double DoubleValue;
    [FieldOffset(8)] internal byte* Utf8;
}

/// <summary>
/// Carries a visitor across a native visit. The native side batches tokens and calls back once per
/// batch. An exception from the visitor must not cross the <see cref="UnmanagedCallersOnlyAttribute"/>
/// frame, so it is captured, the walk is stopped, and the caller rethrows it.
/// </summary>
internal abstract unsafe class VisitContext
{
    private ExceptionDispatchInfo? _fault;

    internal static readonly nint CallbackPtr =
        (nint)(delegate* unmanaged[Cdecl]<VisitToken*, nuint, nint, int>)&Callback;

    private protected abstract void Deliver(VisitToken* tokens, nuint count);

    internal void Rethrow() => _fault?.Throw();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Callback(VisitToken* tokens, nuint count, nint context)
    {
        var ctx = (VisitContext)GCHandle.FromIntPtr(context).Target!;
        try
        {
            ctx.Deliver(tokens, count);
            return 0;
        }
        catch (Exception ex)
        {
            ctx._fault = ExceptionDispatchInfo.Capture(ex);
            return 1;
        }
    }

    /// <summary>
    /// Visits the native document or value <paramref name="target"/>. A struct visitor is copied
    /// into the context and copied back afterwards, so its state survives the call.
    /// </summary>
    internal static void Run<TVisitor>(ref TVisitor visitor, nint target, bool isDocument, bool allowNanInfinity)
        where TVisitor : IJsonVisitor
    {
        if (visitor is null)
        {
            throw new ArgumentNullException(nameof(visitor));
        }

        var context = new VisitContext<TVisitor>(visitor);
        var handle = GCHandle.Alloc(context);
        int err;
        try
        {
            int allow = allowNanInfinity ? 1 : 0;
            nint ctx = GCHandle.ToIntPtr(handle);
            err = isDocument
                ? NativeMethods.DocumentVisit(target, allow, CallbackPtr, ctx)
                : NativeMethods.ValueVisit(target, allow, CallbackPtr, ctx);
        }
        finally
        {
            handle.Free();
            visitor = context.Visitor;
        }
        context.Rethrow();
        SimdJsonException.ThrowIfError(err);
    }
}

internal sealed unsafe class VisitContext<TVisitor>(TVisitor visitor) : VisitContext
    where TVisitor : IJsonVisitor
{
    internal TVisitor Visitor = visitor;

    private protected override void Deliver(VisitToken* t, nuint count)
    {
        for (VisitToken* end = t + count; t < end; t++)
        {
            switch (t->Kind)
            {
                case VisitToken.StartObject: Visitor.OnStartObject(); break;
                case VisitToken.EndObject: Visitor.OnEndObject((int)t->Length); break;
                case VisitToken.StartArray: Visitor.OnStartArray(); break;
                case VisitToken.EndArray: Visitor.OnEndArray((int)t->Length); break;
                case VisitToken.PropertyName: Visitor.OnPropertyName(new ReadOnlySpan<byte>(t->Utf8, (int)t->Length)); break;
                case VisitToken.String: Visitor.OnString(new ReadOnlySpan<byte>(t->Utf8, (int)t->Length)); break;
                case VisitToken.Int64: Visitor.OnInt64(t->Int64Value); break;
                case VisitToken.UInt64: Visitor.OnUInt64(t->UInt64Value); break;
                case VisitToken.Double: Visitor.OnDouble(t->DoubleValue); break;
                case VisitToken.True: Visitor.OnBoolean(true); break;
                case VisitToken.False: Visitor.OnBoolean(false); break;
                case VisitToken.Null: Visitor.OnNull(); break;
            }
        }
    }
}
