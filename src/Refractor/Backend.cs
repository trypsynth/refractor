using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Refractor.Interop;

namespace Refractor;

/// <summary>Receives synthesized audio: interleaved samples in [-1, 1], valid only during the call.</summary>
public delegate void AudioCallback(ReadOnlySpan<float> samples, int channels, int sampleRate);

/// <summary>A voice a backend offers, from <see cref="Backend.GetVoices"/> or <see cref="Backend.Voice"/>.</summary>
/// <param name="Index">Where the voice is in the backend's list. It can change after <see cref="Backend.RefreshVoices"/>.</param>
/// <param name="Name">The voice's name, which is how <see cref="Backend.Voice"/> finds it again after its index changes.</param>
/// <param name="Language">The voice's language, such as "en-US", or null when the backend reports none.</param>
public sealed record Voice(int Index, string Name, string? Language);

/// <summary>
/// A speech, braille or screen reader output. Not thread safe: use one instance from one thread
/// at a time. Check <see cref="GetFeatures"/> before relying on an operation, since an
/// unsupported one throws <see cref="NotSupportedException"/>. Any operation but
/// <see cref="Initialize"/> before initializing throws <see cref="InvalidOperationException"/>, and
/// other failures throw <see cref="PrismException"/>.
/// </summary>
public sealed unsafe class Backend : IDisposable {
	private readonly BackendHandle _handle;
	private string? _name;

	internal Backend(PrismBackend* backend) => _handle = new BackendHandle(backend);

	/// <summary>The backend's name, such as "NVDA" or "SAPI".</summary>
	public string Name {
		get {
			if (_name is not null) return _name;
			using Lease lease = Borrow();
			return _name = Utf8.Decode(PrismNative.BackendName(Native(lease))) ?? string.Empty;
		}
	}

	/// <summary>May probe the system to fill in <see cref="BackendFeatures.IsSupportedAtRuntime"/>, so cache the result.</summary>
	public BackendFeatures GetFeatures() {
		using Lease lease = Borrow();
		return (BackendFeatures)PrismNative.BackendGetFeatures(Native(lease));
	}

	/// <summary>Whether the backend has every one of <paramref name="features"/>.</summary>
	public bool Supports(BackendFeatures features) => (GetFeatures() & features) == features;

	/// <summary>Returns false when it was already initialized, which is not an error.</summary>
	public bool Initialize() {
		using Lease lease = Borrow();
		PrismError error = PrismNative.BackendInitialize(Native(lease));
		if (error == PrismError.AlreadyInitialized) return false;
		Check(error);
		return true;
	}

	/// <summary>Speaks, and may return before the speech ends. Without interrupting, most backends queue.</summary>
	public void Speak(string text, bool interrupt = false) {
		using Lease lease = Borrow();
		using NativeText utf8 = new(text, nameof(text), stackalloc byte[NativeText.StackSize]);
		fixed (byte* native = utf8) Check(PrismNative.BackendSpeak(Native(lease), native, interrupt));
	}

	/// <summary>
	/// Synthesizes to <paramref name="callback"/> instead of the speakers, and returns only when
	/// all audio is delivered. The callback may run on another thread and must not use this
	/// backend. An exception it throws is rethrown here once synthesis ends.
	/// </summary>
	public void SpeakToMemory(string text, AudioCallback callback) {
		ArgumentNullException.ThrowIfNull(callback);
		AudioDelivery delivery = new(callback);
		GCHandle handle = GCHandle.Alloc(delivery);
		try {
			using Lease lease = Borrow();
			using NativeText utf8 = new(text, nameof(text), stackalloc byte[NativeText.StackSize]);
			fixed (byte* native = utf8) {
				PrismError error = PrismNative.BackendSpeakToMemory(Native(lease), native, &DeliverAudio, (void*)GCHandle.ToIntPtr(handle));
				delivery.Failure?.Throw();
				Check(error);
			}
		} finally {
			handle.Free();
		}
	}

	/// <summary>Shows text on the user's braille display.</summary>
	public void Braille(string text) {
		using Lease lease = Borrow();
		using NativeText utf8 = new(text, nameof(text), stackalloc byte[NativeText.StackSize]);
		fixed (byte* native = utf8) Check(PrismNative.BackendBraille(Native(lease), native));
	}

	/// <summary>Speech and braille together. Success can mean only one of them worked.</summary>
	public void Output(string text, bool interrupt = false) {
		using Lease lease = Borrow();
		using NativeText utf8 = new(text, nameof(text), stackalloc byte[NativeText.StackSize]);
		fixed (byte* native = utf8) Check(PrismNative.BackendOutput(Native(lease), native, interrupt));
	}

	/// <summary>Stops this backend's speech and drops its queue. A screen reader's own speech carries on.</summary>
	public void Stop() {
		using Lease lease = Borrow();
		Check(PrismNative.BackendStop(Native(lease)));
	}

	/// <summary>Pauses speech where it is. <see cref="Resume"/> carries on from there.</summary>
	public void Pause() {
		using Lease lease = Borrow();
		Check(PrismNative.BackendPause(Native(lease)));
	}

	/// <summary>Carries on with speech paused by <see cref="Pause"/>.</summary>
	public void Resume() {
		using Lease lease = Borrow();
		Check(PrismNative.BackendResume(Native(lease)));
	}

	/// <summary>Whether speech is in progress.</summary>
	public bool IsSpeaking {
		get {
			using Lease lease = Borrow();
			byte speaking;
			Check(PrismNative.BackendIsSpeaking(Native(lease), &speaking), "reading IsSpeaking");
			return speaking != 0;
		}
	}

	/// <summary>From 0 to 1. Setting a value outside that, or NaN, throws <see cref="ArgumentOutOfRangeException"/>.</summary>
	public float Volume {
		get {
			using Lease lease = Borrow();
			float volume;
			Check(PrismNative.BackendGetVolume(Native(lease), &volume), "reading Volume");
			return volume;
		}
		set {
			CheckLevel(value);
			using Lease lease = Borrow();
			Check(PrismNative.BackendSetVolume(Native(lease), value), "setting Volume");
		}
	}

	/// <summary>From 0 to 1, where 0.5 is always the backend's default. Setting a value outside that, or NaN, throws <see cref="ArgumentOutOfRangeException"/>.</summary>
	public float Rate {
		get {
			using Lease lease = Borrow();
			float rate;
			Check(PrismNative.BackendGetRate(Native(lease), &rate), "reading Rate");
			return rate;
		}
		set {
			CheckLevel(value);
			using Lease lease = Borrow();
			Check(PrismNative.BackendSetRate(Native(lease), value), "setting Rate");
		}
	}

	/// <summary>From 0 to 1. Screen readers do not support it. Setting a value outside that, or NaN, throws <see cref="ArgumentOutOfRangeException"/>.</summary>
	public float Pitch {
		get {
			using Lease lease = Borrow();
			float pitch;
			Check(PrismNative.BackendGetPitch(Native(lease), &pitch), "reading Pitch");
			return pitch;
		}
		set {
			CheckLevel(value);
			using Lease lease = Borrow();
			Check(PrismNative.BackendSetPitch(Native(lease), value), "setting Pitch");
		}
	}

	/// <summary>Picks up newly installed voices. Indexes may move, but setting <see cref="Voice"/> finds a voice from before by its name.</summary>
	public void RefreshVoices() {
		using Lease lease = Borrow();
		Check(PrismNative.BackendRefreshVoices(Native(lease)));
	}

	/// <summary>How many voices the backend has.</summary>
	[Obsolete("Use GetVoices().", DiagnosticId = "REFRACTOR001")]
	public int VoiceCount {
		get {
			using Lease lease = Borrow();
			nuint count;
			Check(PrismNative.BackendCountVoices(Native(lease), &count), "reading VoiceCount");
			return checked((int)count);
		}
	}

	/// <summary>The name of the voice at <paramref name="index"/>.</summary>
	[Obsolete("Use GetVoices(), or Voice for the current voice.", DiagnosticId = "REFRACTOR001")]
	public string GetVoiceName(int index) {
		using Lease lease = Borrow();
		byte* name;
		Check(PrismNative.BackendGetVoiceName(Native(lease), Index(index), &name));
		return Utf8.Decode(name) ?? string.Empty;
	}

	/// <summary>The voice's language, such as "en-US", or null when the backend reports none for it.</summary>
	[Obsolete("Use GetVoices(), or Voice for the current voice.", DiagnosticId = "REFRACTOR001")]
	public string? GetVoiceLanguage(int index) {
		using Lease lease = Borrow();
		byte* language;
		Check(PrismNative.BackendGetVoiceLanguage(Native(lease), Index(index), &language));
		string? decoded = Utf8.Decode(language);
		return string.IsNullOrEmpty(decoded) ? null : decoded;
	}

	/// <summary>The index of the current voice.</summary>
	[Obsolete("Use Voice.", DiagnosticId = "REFRACTOR001")]
	public int VoiceIndex {
		get {
			using Lease lease = Borrow();
			nuint index;
			Check(PrismNative.BackendGetVoice(Native(lease), &index), "reading VoiceIndex");
			return checked((int)index);
		}
		set {
			using Lease lease = Borrow();
			Check(PrismNative.BackendSetVoice(Native(lease), Index(value)), "setting VoiceIndex");
		}
	}

	/// <summary>
	/// The current voice. Setting it selects the voice at its <see cref="Voice.Index"/> when the
	/// name there still matches, and otherwise the voice with its <see cref="Voice.Name"/>, so a
	/// voice kept across <see cref="RefreshVoices"/> still selects the same one. Setting a voice the
	/// backend no longer has throws <see cref="ArgumentException"/>.
	/// </summary>
	public Voice Voice {
		get {
			using Lease lease = Borrow();
			nuint index;
			Check(PrismNative.BackendGetVoice(Native(lease), &index), "reading Voice");
			return ReadVoice(Native(lease), index, "reading Voice");
		}
		set {
			using Lease lease = Borrow();
			Check(PrismNative.BackendSetVoice(Native(lease), FindVoice(Native(lease), value)), "setting Voice");
		}
	}

	/// <summary>Every voice, with its language when the backend reports one. It asks the backend once per voice, so keep the result.</summary>
	public IReadOnlyList<Voice> GetVoices() {
		using Lease lease = Borrow();
		nuint count;
		Check(PrismNative.BackendCountVoices(Native(lease), &count));
		Voice[] voices = new Voice[checked((int)count)];
		for (int index = 0; index < voices.Length; index++) voices[index] = ReadVoice(Native(lease), (nuint)index, nameof(GetVoices));
		return voices;
	}

	/// <summary>How many channels <see cref="SpeakToMemory"/> delivers.</summary>
	public int Channels {
		get {
			using Lease lease = Borrow();
			nuint channels;
			Check(PrismNative.BackendGetChannels(Native(lease), &channels), "reading Channels");
			return checked((int)channels);
		}
	}

	/// <summary>The sample rate <see cref="SpeakToMemory"/> delivers, in hertz.</summary>
	public int SampleRate {
		get {
			using Lease lease = Borrow();
			nuint sampleRate;
			Check(PrismNative.BackendGetSampleRate(Native(lease), &sampleRate), "reading SampleRate");
			return checked((int)sampleRate);
		}
	}

	/// <summary>The engine's native depth. <see cref="SpeakToMemory"/> always delivers 32 bit floats.</summary>
	public int BitDepth {
		get {
			using Lease lease = Borrow();
			nuint bitDepth;
			Check(PrismNative.BackendGetBitDepth(Native(lease), &bitDepth), "reading BitDepth");
			return checked((int)bitDepth);
		}
	}

	/// <summary>Frees this handle. Speech in progress may or may not stop, so call <see cref="Stop"/> first to be sure.</summary>
	public void Dispose() => _handle.Dispose();

	internal static Backend Wrap(PrismBackend* backend) =>
		backend is not null ? new Backend(backend) : throw new PrismException(PrismError.BackendNotAvailable);

	private Lease Borrow() => new(_handle, nameof(Backend));

	private static PrismBackend* Native(in Lease lease) => (PrismBackend*)lease.Pointer;

	private static nuint Index(int index) {
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		return (nuint)index;
	}

	// prism keeps a voice's name only until the next name or language call, so it is decoded first.
	private Voice ReadVoice(PrismBackend* backend, nuint index, string operation) {
		byte* text;
		Check(PrismNative.BackendGetVoiceName(backend, index, &text), operation);
		string name = Utf8.Decode(text) ?? string.Empty;
		PrismError error = PrismNative.BackendGetVoiceLanguage(backend, index, &text);
		if (error != PrismError.NotImplemented) Check(error, operation);
		string? language = error == PrismError.Ok ? Utf8.Decode(text) : null;
		return new Voice(checked((int)index), name, string.IsNullOrEmpty(language) ? null : language);
	}

	// Without a count or a name to check against, the index is all there is to go on.
	private nuint FindVoice(PrismBackend* backend, Voice voice) {
		ArgumentNullException.ThrowIfNull(voice, "value");
		ArgumentOutOfRangeException.ThrowIfNegative(voice.Index, "value");
		nuint index = (nuint)voice.Index;
		nuint count;
		byte* name;
		if (PrismNative.BackendCountVoices(backend, &count) != PrismError.Ok) return index;
		if (index < count && (PrismNative.BackendGetVoiceName(backend, index, &name) != PrismError.Ok || Utf8.Decode(name) == voice.Name)) return index;
		for (index = 0; index < count; index++) {
			if (PrismNative.BackendGetVoiceName(backend, index, &name) == PrismError.Ok && Utf8.Decode(name) == voice.Name) return index;
		}
		throw new ArgumentException($"{Name} has no voice named {voice.Name}.", "value");
	}

	private static void CheckLevel(float value) {
		if (float.IsNaN(value)) throw new ArgumentOutOfRangeException(nameof(value), value, "Must be from 0 to 1.");
		ArgumentOutOfRangeException.ThrowIfNegative(value);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 1f);
	}

	private void Check(PrismError error, [CallerMemberName] string operation = "") {
		if (error == PrismError.Ok) return;
		PrismException inner = new(error);
		throw error switch {
			PrismError.NotImplemented => new NotSupportedException($"{Name} does not support {operation}.", inner),
			PrismError.NotInitialized => new InvalidOperationException($"{Name} has not been initialized. Call Initialize first.", inner),
			_ => inner
		};
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void DeliverAudio(void* userdata, float* samples, nuint sampleCount, nuint channels, nuint sampleRate) {
		AudioDelivery delivery = (AudioDelivery)GCHandle.FromIntPtr((nint)userdata).Target!;
		if (delivery.Failure is not null) return;
		try {
			ReadOnlySpan<float> chunk = samples is null ? [] : new ReadOnlySpan<float>(samples, checked((int)sampleCount));
			delivery.Callback(chunk, (int)channels, (int)sampleRate);
		} catch (Exception error) {
			delivery.Failure = ExceptionDispatchInfo.Capture(error);
		}
	}

	// An exception cannot cross back into prism, so the first one is held and rethrown on the
	// calling thread, and the rest of the audio is dropped.
	private sealed class AudioDelivery(AudioCallback callback) {
		public AudioCallback Callback { get; } = callback;

		public ExceptionDispatchInfo? Failure { get; set; }
	}
}
