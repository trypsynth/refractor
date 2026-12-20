using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace Refractor;

internal static unsafe class Utf8 {
	// prism reads up to the first null, so a string that carries one would be cut short without
	// any error. Refusing it keeps what is spoken the same as what was passed.
	internal static void Check(string value, string parameterName) {
		ArgumentNullException.ThrowIfNull(value, parameterName);
		if (value.Contains('\0')) throw new ArgumentException("The string contains a null character.", parameterName);
	}

	internal static string? Decode(byte* value) => value is null ? null : Marshal.PtrToStringUTF8((nint)value);
}

// A string as null-terminated UTF-8 for one call into prism, written to the caller's stack buffer
// when it fits and to a pooled array otherwise, so passing text allocates nothing.
internal ref struct NativeText {
	internal const int StackSize = 512;
	private readonly Span<byte> _bytes;
	private byte[]? _rented;

	public NativeText(string value, string parameterName, Span<byte> buffer) {
		Utf8.Check(value, parameterName);
		int needed = value.Length <= (buffer.Length - 1) / 3 ? 0 : Encoding.UTF8.GetByteCount(value) + 1;
		if (needed > buffer.Length) buffer = _rented = ArrayPool<byte>.Shared.Rent(needed);
		int written = Encoding.UTF8.GetBytes(value, buffer);
		buffer[written] = 0;
		_bytes = buffer[..(written + 1)];
	}

	public readonly ref byte GetPinnableReference() => ref _bytes.GetPinnableReference();

	public void Dispose() {
		if (_rented is not null) ArrayPool<byte>.Shared.Return(_rented);
		_rented = null;
	}
}
