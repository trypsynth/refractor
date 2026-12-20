namespace Refractor.Tests;

// prism's No Speech backend implements every operation without making a sound, so it drives the
// whole native path on any machine, speech engine or not.
public class NoSpeechTests {
	[Fact]
	public void IsOnlyUsedWhenAskedFor() {
		// That CreateBest skips such a backend is CustomBackendTests' to show. Calling it here would
		// start whatever real engine this machine has, which a test must not depend on.
		using Prism prism = new();
		Assert.True(prism.HasBackend(BackendId.NoSpeech));
		using Backend backend = prism.Create(BackendId.NoSpeech);
		Assert.True(backend.Supports(BackendFeatures.RequiresExplicitSelection));
	}

	[Fact]
	public void AcceptsEveryOperation() {
		using Prism prism = new();
		using Backend backend = prism.Create(BackendId.NoSpeech);
		Assert.True(backend.Initialize());
		backend.Speak("Hello");
		backend.Output("Hello", interrupt: true);
		backend.Braille("Hello");
		backend.Pause();
		backend.Resume();
		backend.Stop();
		Assert.False(backend.IsSpeaking);
		backend.Rate = 0.75f;
		Assert.Equal(0.75f, backend.Rate);
		Assert.Equal([new Voice(0, "No Speech", "und")], backend.GetVoices());
		backend.Voice = backend.GetVoices()[0];
		Assert.Equal(new Voice(0, "No Speech", "und"), backend.Voice);
	}

	[Fact]
	public void SpeakingAllocatesNothing() {
		using Prism prism = new();
		using Backend backend = prism.Create(BackendId.NoSpeech);
		backend.Initialize();
		string text = new('a', 2000);
		backend.Speak("Warm");
		backend.Speak(text);
		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int index = 0; index < 100; index++) {
			backend.Speak("Hello");
			backend.Speak(text);
		}
		Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[Fact]
	public void SynthesizesSilence() {
		using Prism prism = new();
		using Backend backend = prism.Create(BackendId.NoSpeech);
		backend.Initialize();
		int samples = 0;
		backend.SpeakToMemory("Hello", (chunk, channels, sampleRate) => {
			Assert.Equal(backend.Channels, channels);
			Assert.Equal(backend.SampleRate, sampleRate);
			Assert.All(chunk.ToArray(), sample => Assert.Equal(0f, sample));
			samples += chunk.Length;
		});
		Assert.True(samples > 0);
	}
}
