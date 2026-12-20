using Foundation;
using Refractor;
using UIKit;

UIApplication.Main(args, null, typeof(AppDelegate));

[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate {
	private Prism? _prism;
	private Backend? _backend;

	public override UIWindow? Window { get; set; }

	public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions) {
		Window = new UIWindow(UIScreen.MainScreen.Bounds) { RootViewController = new UIViewController() };
		Window.MakeKeyAndVisible();
		_prism = new Prism();
		Console.WriteLine($"REFRACTOR prism {Prism.VersionString}");
		foreach (BackendInfo info in _prism.Backends) Console.WriteLine($"REFRACTOR backend {info.Name}");
		_backend = _prism.CreateBest();
		Console.WriteLine($"REFRACTOR best {_backend.Name}");
		_backend.Speak("Hello from Refractor on iOS.");
		Console.WriteLine("REFRACTOR spoke");
		NSTimer.CreateScheduledTimer(3, _ => Environment.Exit(0));
		return true;
	}
}
