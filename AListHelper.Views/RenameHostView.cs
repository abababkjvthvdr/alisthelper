using System.Windows;
using System.Windows.Controls;

namespace AListHelper.Views;

public sealed class RenameHostView : Grid
{
	private RenameContent? _content;

	public RenameHostView()
	{
		Background = Ui.AppBrush("BgBrush");
		Loaded += (object _, RoutedEventArgs _) =>
		{
			if (_content == null)
			{
				_content = new RenameContent();
				Children.Add(_content);
			}
		};
	}
}
