using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace AListHelper.Views;

public sealed class IconGlyph : FrameworkElement
{
	public static readonly DependencyProperty KindProperty = DependencyProperty.Register("Kind", typeof(string), typeof(IconGlyph), new FrameworkPropertyMetadata("dot", FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty SizeProperty = DependencyProperty.Register("Size", typeof(double), typeof(IconGlyph), new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty ColorProperty = DependencyProperty.Register("Color", typeof(Brush), typeof(IconGlyph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

	private static readonly Dictionary<string, Geometry> Cache = new Dictionary<string, Geometry>();

	public string Kind
	{
		get
		{
			return (string)GetValue(KindProperty);
		}
		set
		{
			SetValue(KindProperty, value);
		}
	}

	public double Size
	{
		get
		{
			return (double)GetValue(SizeProperty);
		}
		set
		{
			SetValue(SizeProperty, value);
		}
	}

	public Brush? Color
	{
		get
		{
			return (Brush)GetValue(ColorProperty);
		}
		set
		{
			SetValue(ColorProperty, value);
		}
	}

	public IconGlyph()
	{
		HorizontalAlignment = HorizontalAlignment.Center;
		VerticalAlignment = VerticalAlignment.Center;
		SnapsToDevicePixels = true;
	}

	private static Geometry Build(string kind, double size)
	{
		string key = kind + "|" + size.ToString("0.##");
		lock (Cache)
		{
			if (Cache.TryGetValue(key, out Geometry value))
			{
				return value;
			}
			Geometry geometry = Geometry.Parse(PathFor(kind));
			if (Math.Abs(size - 16.0) > 0.01)
			{
				TransformGroup transformGroup = new TransformGroup();
				transformGroup.Children.Add(new ScaleTransform(size / 16.0, size / 16.0));
				geometry.Transform = transformGroup;
			}
			try
			{
				geometry.Freeze();
			}
			catch
			{
			}
			Cache[key] = geometry;
			return geometry;
		}
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		double num = Math.Max(8.0, Size);
		return new Size(num, num);
	}

	protected override void OnRender(DrawingContext dc)
	{
		base.OnRender(dc);
		try
		{
			double num = Math.Max(8.0, Size);
			Geometry geometry = Build(Kind ?? "dot", num);
			Brush brush = Color ?? ((Brush)(TryFindResource("TextSecondary") ?? Brushes.DimGray));
			Pen pen = new Pen(brush, Math.Max(1.1, num * 0.09))
			{
				StartLineCap = PenLineCap.Round,
				EndLineCap = PenLineCap.Round,
				LineJoin = PenLineJoin.Round
			};
			if (pen.CanFreeze)
			{
				pen.Freeze();
			}
			dc.DrawGeometry(null, pen, geometry);
		}
		catch
		{
		}
	}

	public static string PathFor(string kind)
	{
		return kind switch
		{
			"search" => "M7,2.5 A4.5,4.5 0 1 1 6.99,2.5 Z M10.4,10.4 L14,14", 
			"hub" => "M2.5,6 L8,2.5 L13.5,6 L8,9.5 Z M5,7.7 L5,12.5 L11,12.5 L11,7.7", 
			"rename" => "M2.5,12.5 L12,3 L14,5 L4.5,14.5 L2,14.5 Z", 
			"gear" => "M8,5.8 A2.2,2.2 0 1 1 7.99,5.8 Z M8,1.6 L8,3.4 M8,12.6 L8,14.4 M1.6,8 L3.4,8 M12.6,8 L14.4,8 M3.5,3.5 L4.8,4.8 M11.2,11.2 L12.5,12.5 M3.5,12.5 L4.8,11.2 M11.2,4.8 L12.5,3.5", 
			"tv" => "M3,5 L13,5 L13,13 L3,13 Z M6,2 L8,4.5 L10,2", 
			"movie" => "M2.5,4 L13.5,4 L13.5,12 L2.5,12 Z M2.5,7.5 L13.5,7.5 M5.5,4 L5.5,7.5 M10.5,4 L10.5,7.5", 
			"refresh" => "M13.5,8 A5.5,5.5 0 1 1 11.9,4.1 M11.9,1.6 L11.9,4.6 L8.9,4.6", 
			"flame" => "M8,14 C5.2,14 3.5,12.2 3.5,10 C3.5,7.2 5.6,5.6 6.6,3 C8,4.2 8.4,5.6 8.4,6.6 C9.6,5.8 9.9,4.6 9.9,3.8 C11.6,5.4 12.5,7.6 12.5,9.8 C12.5,12.2 10.8,14 8,14 Z", 
			"link" => "M6.5,9.5 L9.5,6.5 M6.8,4.6 L8.2,3.2 A2.6,2.6 0 0 1 12.8,7.8 L11.4,9.2 M9.2,11.4 L7.8,12.8 A2.6,2.6 0 0 1 3.2,8.2 L4.6,6.8", 
			"back" => "M7,3 L2.5,8 L7,13 M2.5,8 L13.5,8", 
			"play" => "M4.5,2.5 L13,8 L4.5,13.5 Z", 
			"stop" => "M4,4 L12,4 L12,12 L4,12 Z", 
			"restart" => "M5.5,2.5 L2.5,5.5 L5.5,8.5 M2.5,5.5 L9.5,5.5 A3.5,3.5 0 1 1 9.5,12.5 L7.5,12.5", 
			"globe" => "M8,1.8 A6.2,6.2 0 1 1 7.99,1.8 Z M1.8,8 L14.2,8 M8,1.8 C5.2,4.6 5.2,11.4 8,14.2 M8,1.8 C10.8,4.6 10.8,11.4 8,14.2", 
			"log" => "M3,2.5 L13,2.5 L13,13.5 L3,13.5 Z M5.5,6 L10.5,6 M5.5,8.5 L10.5,8.5 M5.5,11 L9,11", 
			"backup" => "M3.5,13.5 L12.5,13.5 M4.5,9 L8,12.5 L11.5,9 M8,2.5 L8,12", 
			"restore" => "M3.5,2.5 L12.5,2.5 M4.5,7 L8,3.5 L11.5,7 M8,13.5 L8,3.5", 
			"star" => "M8,2 L9.8,5.8 L14,6.4 L11,9.3 L11.7,13.5 L8,11.5 L4.3,13.5 L5,9.3 L2,6.4 L6.2,5.8 Z", 
			"check" => "M2.5,8.5 L6,12 L13.5,3.5", 
			"close" => "M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5", 
			"min" => "M3.5,8 L12.5,8", 
			"max" => "M3.5,3.5 L12.5,3.5 L12.5,12.5 L3.5,12.5 Z", 
			"plus" => "M8,3 L8,13 M3,8 L13,8", 
			"trash" => "M3,4.5 L13,4.5 M6.5,4.5 L6.5,2.5 L9.5,2.5 L9.5,4.5 M4.5,4.5 L5.2,13.5 L10.8,13.5 L11.5,4.5 M7,6.8 L7,11.5 M9,6.8 L9,11.5", 
			"folder" => "M2,4 L6.5,4 L7.8,5.5 L14,5.5 L14,12.5 L2,12.5 Z", 
			"file" => "M4,1.8 L9.5,1.8 L12.5,4.8 L12.5,14.2 L4,14.2 Z M9.5,1.8 L9.5,4.8 L12.5,4.8", 
			"warn" => "M8,2.5 L14.5,13.5 L1.5,13.5 Z M8,6.5 L8,9.5 M8,11.5 L8,11.7", 
			"info" => "M8,1.8 A6.2,6.2 0 1 1 7.99,1.8 Z M8,7.2 L8,11.5 M8,4.8 L8,5.0", 
			"clock" => "M8,1.8 A6.2,6.2 0 1 1 7.99,1.8 Z M8,4.6 L8,8.2 L10.8,9.8", 
			"qr" => "M2.5,2.5 L6,2.5 L6,6 L2.5,6 Z M10,2.5 L13.5,2.5 L13.5,6 L10,6 Z M2.5,10 L6,10 L6,13.5 L2.5,13.5 Z M10,10 L11.5,10 M12,12 L13.5,12 M10,13.5 L11,13.5", 
			"download" => "M8,2.5 L8,10.5 M4.5,7 L8,10.5 L11.5,7 M3,13.5 L13,13.5", 
			"copy" => "M5.5,5.5 L13,5.5 L13,13 L5.5,13 Z M3,10.5 L3,2.5 L11,2.5", 
			"edit" => "M3,13 L2.5,10.5 L10.5,2.5 L13.5,5.5 L5.5,13.5 Z", 
			"send" => "M2,8 L14,2.5 L11,13.5 L7.5,9.5 Z M7.5,9.5 L14,2.5", 
			"eye" => "M1.5,8 C4,4 12,4 14.5,8 C12,12 4,12 1.5,8 Z M8,6 A2,2 0 1 1 7.99,6 Z", 
			"dot" => "M5,8 A3,3 0 1 1 4.99,8 Z", 
			_ => "M3,3 L13,3 L13,13 L3,13 Z", 
		};
	}
}
