using System;
using System.Windows;

namespace AListHelper;

internal static class EntryPoint
{
	[STAThread]
	public static void Main(string[] args)
	{
		App app = new App();
		try
		{
			Application.LoadComponent(app, new Uri("/AListHelper;component/app.xaml", UriKind.Relative));
		}
		catch
		{
		}
		app.Run();
	}
}
