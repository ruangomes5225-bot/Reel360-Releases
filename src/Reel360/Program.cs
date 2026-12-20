using System;
using Adk360.Platform;

namespace Reel360;

public static class Program
{
	private static bool relaunchRequested;

	public static int Main(string[] args)
	{
		XboxApp.ExitOnBackAndStart = false;
		int result = XboxApp.Run<App>(() => new MainView());
		if (!relaunchRequested)
		{
			return result;
		}
		relaunchRequested = false;
		try
		{
			XamTitleLauncher.Launch("game:\\default.xex");
			Console.WriteLine("Reel360: XAM launch request returned; if it did not reopen, start Reel360 from Aurora.");
		}
		catch (Exception ex)
		{
			Console.WriteLine("Reel360 relaunch attempt failed: " + ex.GetBaseException().Message);
		}
		return result;
	}

	public static void RequestRelaunch()
	{
		relaunchRequested = true;
		XboxApp.Exit();
	}
}
