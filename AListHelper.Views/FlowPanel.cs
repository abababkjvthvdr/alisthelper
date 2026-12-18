using System;
using System.Windows;
using System.Windows.Controls;

namespace AListHelper.Views;

public sealed class FlowPanel : Panel
{
	public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register("ItemWidth", typeof(double), typeof(FlowPanel), new FrameworkPropertyMetadata(132.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

	public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register("ItemHeight", typeof(double), typeof(FlowPanel), new FrameworkPropertyMetadata(262.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

	public static readonly DependencyProperty HorizontalGapProperty = DependencyProperty.Register("HorizontalGap", typeof(double), typeof(FlowPanel), new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

	public static readonly DependencyProperty VerticalGapProperty = DependencyProperty.Register("VerticalGap", typeof(double), typeof(FlowPanel), new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

	public double ItemWidth
	{
		get
		{
			return (double)GetValue(ItemWidthProperty);
		}
		set
		{
			SetValue(ItemWidthProperty, value);
		}
	}

	public double ItemHeight
	{
		get
		{
			return (double)GetValue(ItemHeightProperty);
		}
		set
		{
			SetValue(ItemHeightProperty, value);
		}
	}

	public double HorizontalGap
	{
		get
		{
			return (double)GetValue(HorizontalGapProperty);
		}
		set
		{
			SetValue(HorizontalGapProperty, value);
		}
	}

	public double VerticalGap
	{
		get
		{
			return (double)GetValue(VerticalGapProperty);
		}
		set
		{
			SetValue(VerticalGapProperty, value);
		}
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		double num = ((double.IsInfinity(availableSize.Width) || availableSize.Width <= 0.0) ? 900.0 : availableSize.Width);
		double itemWidth = ItemWidth;
		double itemHeight = ItemHeight;
		double horizontalGap = HorizontalGap;
		double verticalGap = VerticalGap;
		int num2 = Math.Max(1, (int)Math.Floor((num + horizontalGap) / (itemWidth + horizontalGap)));
		int num3 = (int)Math.Ceiling((double)InternalChildren.Count / (double)num2);
		foreach (UIElement internalChild in InternalChildren)
		{
			internalChild.Measure(new Size(itemWidth, itemHeight));
		}
		double val = (double)num2 * itemWidth + (double)Math.Max(0, num2 - 1) * horizontalGap;
		double height = (double)num3 * itemHeight + (double)Math.Max(0, num3 - 1) * verticalGap;
		return new Size(Math.Min(num, val), height);
	}

	protected override Size ArrangeOverride(Size finalSize)
	{
		double num = ((finalSize.Width > 0.0) ? finalSize.Width : 900.0);
		double itemWidth = ItemWidth;
		double itemHeight = ItemHeight;
		double horizontalGap = HorizontalGap;
		double verticalGap = VerticalGap;
		int num2 = Math.Max(1, (int)Math.Floor((num + horizontalGap) / (itemWidth + horizontalGap)));
		for (int i = 0; i < InternalChildren.Count; i++)
		{
			int num3 = i / num2;
			int num4 = i % num2;
			InternalChildren[i].Arrange(new Rect((double)num4 * (itemWidth + horizontalGap), (double)num3 * (itemHeight + verticalGap), itemWidth, itemHeight));
		}
		return finalSize;
	}
}
