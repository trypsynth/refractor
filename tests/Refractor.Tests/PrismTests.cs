namespace Refractor.Tests;

public class PrismTests {
	[Fact]
	public void ReportsTheVersionItWasBuiltAs() {
		Assert.True(Prism.Version >= new Version(0, 18, 0), Prism.Version.ToString());
		Assert.StartsWith($"{Prism.Version.Major}.{Prism.Version.Minor}.{Prism.Version.Build}", Prism.VersionString);
	}

	[Fact]
	public void DescribesEveryError() {
		Assert.All(Enum.GetValues<PrismError>(), error => Assert.False(string.IsNullOrWhiteSpace(Prism.GetErrorMessage(error))));
		Assert.NotEqual(Prism.GetErrorMessage(PrismError.Ok), Prism.GetErrorMessage(PrismError.Internal));
	}

	[Fact]
	public void AnExceptionCarriesPrismsMessage() {
		PrismException error = new(PrismError.VoiceNotFound);
		Assert.Equal(PrismError.VoiceNotFound, error.Error);
		Assert.Equal(Prism.GetErrorMessage(PrismError.VoiceNotFound), error.Message);
	}

	[Fact]
	public void ListsThisPlatformsBackends() {
		using Prism prism = new();
		Assert.All(Platform.ExpectedBackends, backend => Assert.Contains(prism.Backends, info => info.Id == backend.Id && info.Name == backend.Name));
	}

	[Fact]
	public void ReadsTheBackendsOnce() {
		using Prism prism = new();
		Assert.Same(prism.Backends, prism.Backends);
		Assert.IsNotType<BackendInfo[]>(prism.Backends);
	}

	[Fact]
	public void ListsBackendsHighestPriorityFirst() {
		using Prism prism = new();
		int[] priorities = [.. prism.Backends.Select(backend => backend.Priority)];
		Assert.Equal(priorities.OrderDescending(), priorities);
	}

	[Fact]
	public void TheKnownIdsMatchTheirNames() {
		using Prism prism = new();
		Assert.All(Platform.ExpectedBackends, backend => {
			Assert.Equal(backend.Id, prism.FindBackend(backend.Name));
		});
	}

	[Fact]
	public void FindsBackendsByExactName() {
		using Prism prism = new();
		Assert.Equal(Platform.AnyBackend.Id, prism.FindBackend(Platform.AnyBackend.Name));
		Assert.Null(prism.FindBackend(Platform.AnyBackend.Name.ToLowerInvariant()));
		Assert.Null(prism.FindBackend("Nothing by this name"));
	}

	[Fact]
	public void TriesToFindBackendsByName() {
		using Prism prism = new();
		Assert.True(prism.TryFindBackend(Platform.AnyBackend.Name, out BackendId found));
		Assert.Equal(Platform.AnyBackend.Id, found);
		Assert.False(prism.TryFindBackend("Nothing by this name", out BackendId missing));
		Assert.Equal(BackendId.Invalid, missing);
	}

	[Fact]
	public void AnUnknownIdIsNotRegistered() {
		using Prism prism = new();
		Assert.False(prism.HasBackend(BackendId.Invalid));
		Assert.DoesNotContain(prism.Backends, backend => backend.Id == new BackendId(42));
		Assert.True(prism.HasBackend(Platform.AnyBackend.Id));
	}

#pragma warning disable REFRACTOR001
	[Fact]
	public void TheLookupsBackendsReplacesStillWork() {
		using Prism prism = new();
		Assert.Equal(prism.Backends.Select(backend => backend.Id), prism.GetBackendIds());
		Assert.All(prism.Backends, backend => {
			Assert.Equal(backend.Name, prism.GetBackendName(backend.Id));
			Assert.Equal(backend.Priority, prism.GetBackendPriority(backend.Id));
		});
		Assert.Null(prism.GetBackendName(new BackendId(42)));
		Assert.Null(prism.GetBackendPriority(new BackendId(42)));
	}
#pragma warning restore REFRACTOR001

	[Fact]
	public void CreatingAnUnknownBackendThrows() {
		using Prism prism = new();
		PrismException error = Assert.Throws<PrismException>(() => prism.Create(new BackendId(42)));
		Assert.Equal(PrismError.BackendNotAvailable, error.Error);
	}

	[Fact]
	public void NothingIsCachedUntilAcquired() {
		using Prism prism = new();
		Assert.Null(prism.GetCachedBackend(BackendId.Sapi));
	}

	[Fact]
	public void AStringWithANullCharacterIsRefused() {
		using Prism prism = new();
		Assert.Throws<ArgumentException>(() => prism.FindBackend("NV\0DA"));
	}

	[Fact]
	public void ADisposedContextRefusesToWork() {
		Prism prism = new();
		prism.Dispose();
		Assert.Throws<ObjectDisposedException>(() => prism.Backends);
		prism.Dispose();
	}

	[Fact]
	public void OptionsRefuseWhatPrismCannotTake() {
		Assert.Throws<ArgumentOutOfRangeException>(() => new PrismOptions { PollInterval = TimeSpan.Zero });
		Assert.Throws<ArgumentOutOfRangeException>(() => new PrismOptions { MaxBackoff = TimeSpan.FromDays(50) });
		Assert.Throws<ArgumentOutOfRangeException>(() => new PrismOptions { DebounceSamples = 0 });
		PrismOptions options = new() { PollInterval = TimeSpan.FromMilliseconds(1), DebounceSamples = 1, MaxBackoff = null };
		Assert.Equal(TimeSpan.FromMilliseconds(1), options.PollInterval);
	}

	[Fact]
	public void EverythingCanBeDisposedTwice() {
		using RegistryBuilder builder = new();
		Registry registry = builder.Freeze();
		Prism prism = new(new PrismOptions { Registry = registry });
		Backend backend = prism.Create(BackendId.NoSpeech);
		backend.Dispose();
		backend.Dispose();
		prism.Dispose();
		prism.Dispose();
		registry.Dispose();
		registry.Dispose();
		builder.Dispose();
		Assert.Throws<ObjectDisposedException>(() => backend.Name);
		Assert.Throws<ObjectDisposedException>(registry.Retain);
		Assert.Throws<ObjectDisposedException>(builder.Freeze);
	}

	[Fact]
	public void ADisposedRegistryCannotBeBound() {
		using RegistryBuilder builder = new();
		Registry registry = builder.Freeze();
		registry.Dispose();
		Assert.Throws<ObjectDisposedException>(() => new Prism(new PrismOptions { Registry = registry }));
	}

	[Fact]
	public void BackendIdsPrintAsHex() {
		Assert.Equal("0x89CC19C5C4AC1A56", BackendId.Nvda.ToString());
		Assert.False(BackendId.Invalid.IsValid);
		Assert.True(BackendId.Sapi.IsValid);
	}
}
