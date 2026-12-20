using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Reel360;

internal static class XamTitleLauncher
{
	[DllImport("xam.xex", EntryPoint = "#420", ExactSpelling = true)]
	private static extern void XamLoaderLaunchTitle(nint path, uint flags);

	public static void Launch(string gamePath)
	{
		if (string.IsNullOrWhiteSpace(gamePath) || gamePath.IndexOf('\0') >= 0 || gamePath.Any((char c) => c > '\u007f'))
		{
			throw new ArgumentException("XAM launch paths must be non-empty ASCII without embedded NUL characters.", "gamePath");
		}
		byte[] bytes = Encoding.ASCII.GetBytes(gamePath + "\0");
		nint num = Marshal.AllocHGlobal(bytes.Length);
		try
		{
			Marshal.Copy(bytes, 0, num, bytes.Length);
			XamLoaderLaunchTitle(num, 0u);
		}
		finally
		{
			Marshal.FreeHGlobal(num);
		}
	}
}
