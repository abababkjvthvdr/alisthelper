namespace AListHelper.Views;

public sealed class RenameWindow : ChromeWindow
{
	public RenameWindow()
	{
		Width = 1100.0;
		Height = 820.0;
		MinWidth = 900.0;
		MinHeight = 600.0;
		RenameContent content = new RenameContent();
		BuildShell("Infuse 改名", content);
	}
}
