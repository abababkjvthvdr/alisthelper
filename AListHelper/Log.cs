using System;
using System.IO;
using System.Linq;
using System.Text;

namespace AListHelper;

public static class Log
{
	private static readonly object Gate = new object();

	private const int MaxBytes = 2097152;

	public static string LogPath => Path.Combine(Path.GetDirectoryName(AppSettings.FilePath), "app.log");

	public static string Dir => Path.GetDirectoryName(AppSettings.FilePath);

	public static event Action<string>? OnLine;

	public static string ReadFrom(string path, ref long checkpoint, int maxChars = 200000)
	{
		try
		{
			if (!File.Exists(path))
			{
				return "";
			}
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			if (checkpoint > fileStream.Length)
			{
				checkpoint = 0L;
			}
			fileStream.Seek(checkpoint, SeekOrigin.Begin);
			using StreamReader streamReader = new StreamReader(fileStream, Encoding.UTF8);
			string text = streamReader.ReadToEnd();
			checkpoint = fileStream.Position;
			if (text.Length > maxChars)
			{
				string text2 = text;
				text = text2.Substring(text2.Length - maxChars);
			}
			return text;
		}
		catch
		{
			return "";
		}
	}

	public static void Write(string msg)
	{
		Append("信息", msg);
	}

	public static void Warn(string msg)
	{
		Append("警告", msg);
	}

	public static void Error(string msg)
	{
		Append("错误", msg);
	}

	public static string ReadFrom(string path, ref int cursor)
	{
		try
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return "";
			}
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			if (cursor < 0 || cursor > fileStream.Length)
			{
				cursor = 0;
			}
			fileStream.Seek(cursor, SeekOrigin.Begin);
			using StreamReader streamReader = new StreamReader(fileStream, Encoding.UTF8);
			string result = streamReader.ReadToEnd();
			cursor = (int)fileStream.Position;
			return result;
		}
		catch (Exception ex)
		{
			return "读取日志失败：" + ex.Message;
		}
	}

	public static string Tail(int lines = 200)
	{
		try
		{
			if (!File.Exists(LogPath))
			{
				return "";
			}
			string[] array = File.ReadAllLines(LogPath);
			return string.Join(Environment.NewLine, array.Skip(Math.Max(0, array.Length - lines)));
		}
		catch (Exception ex)
		{
			return "读取日志失败：" + ex.Message;
		}
	}

	private static void Append(string level, string msg)
	{
		string text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {msg}";
		lock (Gate)
		{
			try
			{
				FileInfo fileInfo = new FileInfo(LogPath);
				if (fileInfo.Exists && fileInfo.Length > 2097152)
				{
					string text2 = LogPath + ".1";
					if (File.Exists(text2))
					{
						File.Delete(text2);
					}
					File.Move(LogPath, text2);
				}
				File.AppendAllText(LogPath, text + Environment.NewLine);
			}
			catch
			{
			}
		}
		try
		{
			OnLine?.Invoke(text);
		}
		catch
		{
		}
	}
}
