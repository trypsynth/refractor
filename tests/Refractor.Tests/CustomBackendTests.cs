namespace Refractor.Tests;

public class CustomBackendTests {
	private const string Name = "Recording";
	private const int HighestPriority = 1_000_000;

	[Fact]
	public void RegistersUnderTheNameGiven() {
		using Harness harness = new();
		Assert.Equal(harness.Id, harness.Prism.FindBackend(Name));
		Assert.Equal(new BackendInfo(harness.Id, Name, HighestPriority), harness.Prism.Backends[0]);
		Assert.Contains(harness.Prism.Backends, backend => backend.Id == Platform.AnyBackend.Id);
	}

	[Fact]
	public void ANewInstanceMustBeInitializedFirst() {
		using Harness harness = new();
		using Backend backend = harness.Prism.Create(harness.Id);
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => backend.Speak("Too soon"));
		Assert.Equal(PrismError.NotInitialized, Assert.IsType<PrismException>(error.InnerException).Error);
		Assert.True(backend.Initialize());
		Assert.False(backend.Initialize());
		Assert.True(harness.Last.Initialized);
	}

	[Fact]
	public void SpeechReachesTheBackendIntact() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		backend.Speak("Café, naïve, 😀");
		backend.Speak("Now", interrupt: true);
		Assert.Equal([("Café, naïve, 😀", false), ("Now", true)], harness.Last.Spoken);
	}

	[Theory]
	[InlineData(169)]
	[InlineData(170)]
	[InlineData(171)]
	[InlineData(5000)]
	public void TextOfAnyLengthReachesTheBackendIntact(int length) {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		string text = new('€', length);
		string mixed = string.Concat(Enumerable.Repeat("Café 😀 ", length / 8 + 1));
		backend.Speak(text);
		backend.Speak(mixed);
		Assert.Equal([(text, false), (mixed, false)], harness.Last.Spoken);
	}

	[Fact]
	public void TheBestBackendIsTheHighestPriorityThatStarts() {
		using Harness harness = new();
		using Backend backend = harness.Prism.CreateBest();
		Assert.Equal(Name, backend.Name);
	}

	[Fact]
	public void ReportsDeclaredFeaturesAndLiveAvailability() {
		using Harness harness = new();
		using Backend backend = harness.Prism.Create(harness.Id);
		Assert.Equal(RecordingBackend.Features | BackendFeatures.IsSupportedAtRuntime, backend.GetFeatures());
		Assert.True(backend.Supports(BackendFeatures.Speak | BackendFeatures.Braille));
	}

	[Fact]
	public void AnUndeclaredOperationIsNotSupported() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend("SpeechOnly", 1, BackendFeatures.Speak, () => new RecordingBackend());
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend backend = prism.Create(id);
		backend.Initialize();
		Assert.Equal(BackendFeatures.Speak | BackendFeatures.IsSupportedAtRuntime, backend.GetFeatures());
		NotSupportedException error = Assert.Throws<NotSupportedException>(backend.Pause);
		Assert.Equal("SpeechOnly does not support Pause.", error.Message);
		Assert.Equal(PrismError.NotImplemented, Assert.IsType<PrismException>(error.InnerException).Error);
		Assert.Equal("SpeechOnly does not support reading Rate.", Assert.Throws<NotSupportedException>(() => backend.Rate).Message);
		Assert.Throws<NotSupportedException>(() => backend.Braille("Hello"));
		Assert.Throws<NotSupportedException>(() => backend.GetVoices());
	}

	[Fact]
	public void FindsTheOperationsABackendOverrides() {
		using RegistryBuilder builder = new();
		BackendId everything = builder.AddBackend<RecordingBackend>("Everything", 1);
		BackendId speech = builder.AddBackend<SpeechOnlyBackend>("Speech", 1);
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend all = prism.Create(everything);
		using Backend one = prism.Create(speech);
		Assert.Equal(RecordingBackend.Features | BackendFeatures.IsSupportedAtRuntime, all.GetFeatures());
		Assert.Equal(BackendFeatures.Speak | BackendFeatures.IsSupportedAtRuntime, one.GetFeatures());
	}

	[Fact]
	public void AFoundBackendTakesItsKindSeparately() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend<SpeechOnlyBackend>("Reader", 1, BackendFeatures.IsScreenReader | BackendFeatures.RequiresExplicitSelection);
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend backend = prism.Create(id);
		Assert.Equal(BackendFeatures.Speak | BackendFeatures.IsScreenReader | BackendFeatures.RequiresExplicitSelection | BackendFeatures.IsSupportedAtRuntime, backend.GetFeatures());
	}

	[Fact]
	public void AKindCannotNameAnOperation() {
		using RegistryBuilder builder = new();
		ArgumentException error = Assert.Throws<ArgumentException>(() => builder.AddBackend<SpeechOnlyBackend>("Wrong", 1, BackendFeatures.Pause));
		Assert.Equal("kind", error.ParamName);
	}

	[Fact]
	public void ABackendOverridingNothingIsRefused() {
		using RegistryBuilder builder = new();
		Assert.Throws<ArgumentException>(() => builder.AddBackend<InertBackend>("Inert", 1));
	}

	[Fact]
	public void AMethodHidingAnOperationIsNotAnOverride() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend<HidingBackend>("Hiding", 1);
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend backend = prism.Create(id);
		Assert.Equal(BackendFeatures.Speak | BackendFeatures.IsSupportedAtRuntime, backend.GetFeatures());
	}

	[Fact]
	public void ADeclaredOperationLeftAsTheDefaultIsNotSupported() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend("NoPause", 1, BackendFeatures.Speak | BackendFeatures.Pause, () => new SpeechOnlyBackend());
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend backend = prism.Create(id);
		backend.Initialize();
		Assert.Throws<NotSupportedException>(backend.Pause);
	}

	[Fact]
	public void BraillesAndOutputsBothWays() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		backend.Braille("Dots");
		backend.Output("Both", interrupt: true);
		Assert.Equal(["Dots"], harness.Last.Brailled);
		Assert.Equal([("Both", true)], harness.Last.Outputs);
	}

	[Fact]
	public void PausesAndResumes() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		backend.Pause();
		Assert.True(harness.Last.Paused);
		backend.Resume();
		Assert.False(harness.Last.Paused);
	}

	[Fact]
	public void RateAndPitchRoundTrip() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		backend.Rate = 0.9f;
		backend.Pitch = 0.2f;
		Assert.Equal(0.9f, backend.Rate);
		Assert.Equal(0.2f, backend.Pitch);
		Assert.Throws<ArgumentOutOfRangeException>(() => backend.Rate = -0.1f);
		Assert.Throws<ArgumentOutOfRangeException>(() => backend.Pitch = 1.1f);
		Assert.Equal(0.9f, backend.Rate);
	}

	[Fact]
	public void RefreshesVoices() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		backend.RefreshVoices();
		Assert.Equal(1, harness.Last.Refreshes);
		Assert.Equal(3, backend.GetVoices().Count);
	}

	[Fact]
	public void APrismErrorFromTheBackendComesBackUnchanged() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		harness.Last.Failure = new PrismException(PrismError.SpeakFailure);
		Assert.Equal(PrismError.SpeakFailure, Assert.Throws<PrismException>(() => backend.Speak("Hello")).Error);
	}

	[Fact]
	public void AnyOtherExceptionBecomesAnInternalError() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		harness.Last.Failure = new InvalidOperationException("Engine fell over");
		Assert.Equal(PrismError.Internal, Assert.Throws<PrismException>(() => backend.Speak("Hello")).Error);
	}

	[Fact]
	public void StopsAndReportsSpeakingState() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		Assert.False(backend.IsSpeaking);
		backend.Speak("Hello");
		Assert.True(backend.IsSpeaking);
		backend.Stop();
		Assert.False(backend.IsSpeaking);
	}

	[Fact]
	public void VolumeRoundTripsAndRefusesValuesOutOfRange() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		Assert.Equal(0.5f, backend.Volume);
		backend.Volume = 0.8f;
		Assert.Equal(0.8f, backend.Volume);
		Assert.Equal("value", Assert.Throws<ArgumentOutOfRangeException>(() => backend.Volume = 1.5f).ParamName);
		Assert.Throws<ArgumentOutOfRangeException>(() => backend.Volume = float.NaN);
		Assert.Throws<ArgumentOutOfRangeException>(() => backend.Volume = -0.01f);
		backend.Volume = 0f;
		backend.Volume = 1f;
		Assert.Equal(1f, backend.Volume);
	}

	[Fact]
	public void ListsVoicesWithTheirLanguages() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		IReadOnlyList<Voice> voices = backend.GetVoices();
		Assert.Equal([new Voice(0, "Alpha", "en-US"), new Voice(1, "Bravo", "fr-FR"), new Voice(2, "Charlie", "de-DE")], voices);
	}

	[Fact]
	public void SwitchesVoices() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		IReadOnlyList<Voice> voices = backend.GetVoices();
		Assert.Equal(voices[0], backend.Voice);
		backend.Voice = voices[2];
		Assert.Equal(voices[2], backend.Voice);
	}

	[Fact]
	public void RefusesAVoiceTheBackendDoesNotHave() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		ArgumentException error = Assert.Throws<ArgumentException>(() => backend.Voice = new Voice(5, "Zulu", null));
		Assert.Equal("value", error.ParamName);
		Assert.Equal("Recording has no voice named Zulu. (Parameter 'value')", error.Message);
		Assert.Throws<ArgumentNullException>(() => backend.Voice = null!);
		Assert.Throws<ArgumentOutOfRangeException>(() => backend.Voice = new Voice(-1, "Alpha", null));
		Assert.Equal("Alpha", backend.Voice.Name);
	}

	[Fact]
	public void AVoiceKeptAcrossARefreshFindsItsNewIndex() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend<GrowingBackend>("Growing", 1);
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend backend = prism.Create(id);
		backend.Initialize();
		Voice charlie = backend.GetVoices()[2];
		backend.RefreshVoices();
		backend.Voice = charlie;
		Assert.Equal(new Voice(3, "Charlie", null), backend.Voice);
	}

#pragma warning disable REFRACTOR001
	[Fact]
	public void TheMembersVoiceReplacesStillWork() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		Assert.Equal(3, backend.VoiceCount);
		Assert.Equal("Charlie", backend.GetVoiceName(2));
		Assert.Equal("de-DE", backend.GetVoiceLanguage(2));
		backend.VoiceIndex = 2;
		Assert.Equal(2, backend.VoiceIndex);
		Assert.Equal(PrismError.VoiceNotFound, Assert.Throws<PrismException>(() => backend.VoiceIndex = 9).Error);
		Assert.Throws<ArgumentOutOfRangeException>(() => backend.VoiceIndex = -1);
	}
#pragma warning restore REFRACTOR001

	[Fact]
	public void ReportsTheAudioFormat() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		Assert.Equal(2, backend.Channels);
		Assert.Equal(22050, backend.SampleRate);
		Assert.Equal(16, backend.BitDepth);
	}

	[Fact]
	public void SynthesizesToMemoryInChunks() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		List<float> samples = [];
		List<(int Channels, int SampleRate)> formats = [];
		backend.SpeakToMemory("Hello", (chunk, channels, sampleRate) => {
			samples.AddRange(chunk.ToArray());
			formats.Add((channels, sampleRate));
		});
		Assert.Equal([0.25f, -0.25f, 0.5f, -0.5f, 1f, -1f], samples);
		Assert.All(formats, format => Assert.Equal((2, 22050), format));
	}

	[Fact]
	public void AnExceptionFromTheAudioCallbackIsRethrown() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		int calls = 0;
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => backend.SpeakToMemory("Hello", (_, _, _) => {
			calls++;
			throw new InvalidOperationException("Disk full");
		}));
		Assert.Equal("Disk full", error.Message);
		Assert.Equal(1, calls);
	}

	[Fact]
	public void EveryCreatedInstanceGetsItsOwnBackend() {
		using Harness harness = new();
		using Backend first = harness.CreateInitialized();
		using Backend second = harness.CreateInitialized();
		first.Volume = 0.1f;
		Assert.Equal(0.5f, second.Volume);
		Assert.Equal(2, harness.Created.Count);
	}

	[Fact]
	public void AcquiredInstancesShareOneBackend() {
		using Harness harness = new();
		using Backend first = harness.Prism.Acquire(harness.Id);
		first.Initialize();
		using Backend second = harness.Prism.Acquire(harness.Id);
		Assert.False(second.Initialize());
		first.Volume = 0.1f;
		Assert.Equal(0.1f, second.Volume);
		using Backend cached = harness.Prism.GetCachedBackend(harness.Id)!;
		Assert.Equal(0.1f, cached.Volume);
		Assert.Single(harness.Created);
	}

	[Fact]
	public void FreeingTheLastHandleDisposesTheBackend() {
		using Harness harness = new();
		Backend backend = harness.CreateInitialized();
		RecordingBackend recording = harness.Last;
		Assert.False(recording.Disposed);
		backend.Dispose();
		Assert.True(recording.Disposed);
		Assert.Throws<ObjectDisposedException>(() => backend.Name);
	}

	[Fact]
	public void AFactoryReturningNullFailsTheCreation() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend("Refuses", 1, BackendFeatures.Speak, () => null);
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		Assert.Equal(PrismError.BackendNotAvailable, Assert.Throws<PrismException>(() => prism.Create(id)).Error);
	}

	[Fact]
	public void TheRegistryCanBeDisposedOnceBound() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend(Name, 1, RecordingBackend.Features, () => new RecordingBackend());
		Prism prism;
		using (Registry registry = builder.Freeze()) {
			prism = new Prism(new PrismOptions { Registry = registry });
		}
		using (prism) {
			using Backend backend = prism.Create(id);
			Assert.True(backend.Initialize());
		}
	}

	[Fact]
	public void ARetainedRegistryOutlivesTheOriginal() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend(Name, 1, RecordingBackend.Features, () => new RecordingBackend());
		Registry original = builder.Freeze();
		using Registry retained = original.Retain();
		original.Dispose();
		using Prism prism = new(new PrismOptions { Registry = retained });
		Assert.True(prism.HasBackend(id));
	}

	[Fact]
	public void RefusesADuplicateOrBuiltInName() {
		using RegistryBuilder builder = new();
		builder.AddBackend(Name, 1, BackendFeatures.Speak, () => new RecordingBackend());
		Assert.Equal(PrismError.InvalidOperation, Assert.Throws<PrismException>(() => builder.AddBackend(Name, 1, BackendFeatures.Speak, () => new RecordingBackend())).Error);
		Assert.Equal(PrismError.InvalidOperation, Assert.Throws<PrismException>(() => builder.AddBackend(Platform.AnyBackend.Name, 1, BackendFeatures.Speak, () => new RecordingBackend())).Error);
	}

	[Fact]
	public void ASinkKeptPastItsCallRefusesToWrite() {
		KeepingBackend keeping = new();
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend("Keeping", 1, BackendFeatures.SpeakToMemory, () => keeping);
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend backend = prism.Create(id);
		backend.Initialize();
		int delivered = 0;
		backend.SpeakToMemory("Hello", (samples, _, _) => delivered += samples.Length);
		Assert.Equal(3, delivered);
		Assert.Throws<ObjectDisposedException>(() => keeping.Kept!.Write([0.5f], 1, 22050));
	}

	[Fact]
	public void AnEmptyVoiceLanguageReadsAsNone() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend("Unlabelled", 1, BackendFeatures.CountVoices | BackendFeatures.GetVoiceName | BackendFeatures.GetVoiceLanguage, () => new UnlabelledBackend());
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend backend = prism.Create(id);
		backend.Initialize();
		Assert.Equal([new Voice(0, "Plain", null)], backend.GetVoices());
	}

	[Fact]
	public void AnIndexTooLargeForAnIntIsOutOfRange() {
		using Harness harness = new();
		using Backend backend = harness.CreateInitialized();
		harness.Last.Failure = new OverflowException();
		Assert.Equal(PrismError.RangeOutOfBounds, Assert.Throws<PrismException>(() => backend.Speak("Hello")).Error);
	}

	[Fact]
	public void TheBestSkipsABackendThatMustBeAskedFor() {
		using RegistryBuilder builder = new();
		BackendId hidden = builder.AddBackend("Hidden", HighestPriority, BackendFeatures.Speak | BackendFeatures.RequiresExplicitSelection, () => new RecordingBackend());
		builder.AddBackend("Shown", HighestPriority - 1, BackendFeatures.Speak, () => new RecordingBackend());
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using (Backend best = prism.CreateBest()) Assert.Equal("Shown", best.Name);
		using (Backend best = prism.AcquireBest()) Assert.Equal("Shown", best.Name);
		using Backend asked = prism.Create(hidden);
		Assert.Equal("Hidden", asked.Name);
	}

	[Fact]
	public void ReportsTheDeclaredKindOfBackend() {
		using RegistryBuilder builder = new();
		BackendId id = builder.AddBackend("Reader", 1, BackendFeatures.Speak | BackendFeatures.IsScreenReader, () => new RecordingBackend());
		using Registry registry = builder.Freeze();
		using Prism prism = new(new PrismOptions { Registry = registry });
		using Backend backend = prism.Create(id);
		Assert.True(backend.Supports(BackendFeatures.IsScreenReader));
		Assert.False(backend.Supports(BackendFeatures.IsSpeechEngine));
	}

	[Fact]
	public void RefusesABackendThatIsBothAScreenReaderAndASpeechEngine() {
		using RegistryBuilder builder = new();
		PrismException error = Assert.Throws<PrismException>(() => builder.AddBackend(Name, 1, BackendFeatures.Speak | BackendFeatures.IsScreenReader | BackendFeatures.IsSpeechEngine, () => new RecordingBackend()));
		Assert.Equal(PrismError.InvalidParameter, error.Error);
	}

	[Fact]
	public void RefusesANegativePriority() {
		using RegistryBuilder builder = new();
		Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddBackend(Name, -1, BackendFeatures.Speak, () => new RecordingBackend()));
	}

	[Fact]
	public void ABuilderFreezesOnce() {
		using RegistryBuilder builder = new();
		using Registry registry = builder.Freeze();
		Assert.Throws<InvalidOperationException>(builder.Freeze);
	}

	[Fact]
	public void AMissingPluginFailsToLoad() {
		using RegistryBuilder builder = new();
		PrismException error = Assert.Throws<PrismException>(() => builder.AddLibrary(Path.Combine(AppContext.BaseDirectory, "no-such-plugin.dll")));
		Assert.Equal(PrismError.LibraryLoadFailed, error.Error);
	}

	private sealed class SpeechOnlyBackend : CustomBackend {
		public override void Speak(string text, bool interrupt) { }
	}

	private sealed class InertBackend : CustomBackend;

	private sealed class GrowingBackend : CustomBackend {
		private readonly List<string> _voices = ["Alpha", "Bravo", "Charlie"];
		private int _voice;

		public override void RefreshVoices() => _voices.Insert(0, "Newer");

		public override int CountVoices() => _voices.Count;

		public override string GetVoiceName(int index) => _voices[index];

		public override void SetVoice(int index) => _voice = index;

		public override int GetVoice() => _voice;
	}

	private sealed class HidingBackend : CustomBackend {
		public override void Speak(string text, bool interrupt) { }

		public new void Pause() { }
	}

	private sealed class KeepingBackend : CustomBackend {
		public AudioSink? Kept { get; private set; }

		public override void SpeakToMemory(string text, AudioSink sink) {
			Kept = sink;
			sink.Write([0.1f, 0.2f, 0.3f], 1, 22050);
		}
	}

	private sealed class UnlabelledBackend : CustomBackend {
		public override int CountVoices() => 1;

		public override string GetVoiceName(int index) => "Plain";

		public override string GetVoiceLanguage(int index) => "";
	}

	private sealed class Harness : IDisposable {
		private readonly Registry _registry;

		public Harness() {
			using RegistryBuilder builder = new();
			Id = builder.AddBackend(Name, HighestPriority, RecordingBackend.Features, () => {
				RecordingBackend backend = new();
				lock (Created) Created.Add(backend);
				return backend;
			});
			_registry = builder.Freeze();
			Prism = new Prism(new PrismOptions { Registry = _registry });
		}

		public BackendId Id { get; }

		public Prism Prism { get; }

		public List<RecordingBackend> Created { get; } = [];

		public RecordingBackend Last => Created[^1];

		public Backend CreateInitialized() {
			Backend backend = Prism.Create(Id);
			backend.Initialize();
			return backend;
		}

		public void Dispose() {
			Prism.Dispose();
			_registry.Dispose();
		}
	}
}
