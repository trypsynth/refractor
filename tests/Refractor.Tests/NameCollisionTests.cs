using Microsoft.Extensions.Logging;

namespace Refractor.Tests;

// ASP.NET Core and worker projects import Microsoft.Extensions.Logging everywhere, so Refractor's
// names must not collide with it. This file only compiles while they do not.
public class NameCollisionTests {
	[Fact]
	public void PrismsLogLevelSitsBesideMicrosoftExtensionsLogging() {
		LogLevel logging = LogLevel.Warning;
		PrismLogLevel prism = PrismLogLevel.Warning;
		Assert.Equal(logging.ToString(), prism.ToString());
	}
}
