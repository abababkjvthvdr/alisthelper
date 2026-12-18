using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace AListHelper;

internal static class SelfZip
{
	private const uint EocdSig = 101010256u;

	private const uint CentralSig = 33639248u;

	private const uint LocalSig = 67324752u;

	public static byte[]? FindEntry(string zipPath, string entryName)
	{
		using FileStream fileStream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		long num = FindEocd(fileStream);
		if (num < 0)
		{
			return null;
		}
		long num2 = num;
		fileStream.Position = num2 + 10;
		ushort num3 = ReadU16(fileStream);
		uint num4 = ReadU32(fileStream);
		uint num5 = ReadU32(fileStream);
		long num6 = num2 - num4;
		long num7 = num6 - num5;
		if (num7 < 0)
		{
			num7 = 0L;
		}
		fileStream.Position = num6;
		bool flag = false;
		for (int i = 0; i < num3; i++)
		{
			if (ReadU32(fileStream) != 33639248)
			{
				if (i != 0 || flag)
				{
					return null;
				}
				flag = true;
				fileStream.Position = num5;
				if (ReadU32(fileStream) != 33639248)
				{
					return null;
				}
				fileStream.Position -= 4L;
			}
			fileStream.Position += 6L;
			ushort num8 = ReadU16(fileStream);
			fileStream.Position += 4L;
			uint num9 = ReadU32(fileStream);
			uint num10 = ReadU32(fileStream);
			uint capacity = ReadU32(fileStream);
			ushort num11 = ReadU16(fileStream);
			ushort num12 = ReadU16(fileStream);
			ushort num13 = ReadU16(fileStream);
			fileStream.Position += 8L;
			uint num14 = ReadU32(fileStream);
			byte[] array = new byte[num11];
			fileStream.ReadExactly(array, 0, num11);
			string a = Encoding.UTF8.GetString(array).Replace('\\', '/');
			if (!string.Equals(a, entryName, StringComparison.OrdinalIgnoreCase))
			{
				fileStream.Position += num12 + num13;
				continue;
			}
			long position = fileStream.Position;
			fileStream.Position = num7 + num14;
			if (ReadU32(fileStream) != 67324752)
			{
				fileStream.Position = position;
				return null;
			}
			fileStream.Position += 22L;
			ushort num15 = ReadU16(fileStream);
			ushort num16 = ReadU16(fileStream);
			fileStream.Position += num15 + num16;
			byte[] array2 = new byte[num10];
			fileStream.ReadExactly(array2, 0, array2.Length);
			switch (num8)
			{
			case 0:
				return array2;
			default:
				return null;
			case 8:
			{
				using MemoryStream stream = new MemoryStream(array2);
				using DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress);
				using MemoryStream memoryStream = new MemoryStream((int)capacity);
				deflateStream.CopyTo(memoryStream);
				return memoryStream.ToArray();
			}
			}
		}
		return null;
	}

	public static bool HasZipDirectory(string path)
	{
		try
		{
			using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			return FindEocd(fs) >= 0;
		}
		catch
		{
			return false;
		}
	}

	private static long FindEocd(FileStream fs)
	{
		long length = fs.Length;
		int num = (int)Math.Min(1048576L, length);
		byte[] array = new byte[num];
		fs.Position = length - num;
		fs.ReadExactly(array, 0, num);
		long num2 = -1L;
		for (int num3 = num - 4; num3 >= 0; num3--)
		{
			if (array[num3] == 80 && array[num3 + 1] == 75 && array[num3 + 2] == 5 && array[num3 + 3] == 6 && num3 + 22 <= num)
			{
				uint num4 = (uint)(array[num3 + 12] | (array[num3 + 13] << 8) | (array[num3 + 14] << 16) | (array[num3 + 15] << 24));
				uint num5 = (uint)(array[num3 + 16] | (array[num3 + 17] << 8) | (array[num3 + 18] << 16) | (array[num3 + 19] << 24));
				int num6 = array[num3 + 20] | (array[num3 + 21] << 8);
				long num7 = length - num + num3;
				if (num3 + 22 + num6 == num)
				{
					return num7;
				}
				if (num2 < 0 && num7 - num4 >= 0 && num4 != 0 && num5 >= 0)
				{
					num2 = num7;
				}
			}
		}
		return num2;
	}

	private static ushort ReadU16(Stream s)
	{
		byte[] array = new byte[2];
		s.ReadExactly(array, 0, 2);
		return (ushort)(array[0] | (array[1] << 8));
	}

	private static uint ReadU32(Stream s)
	{
		byte[] array = new byte[4];
		s.ReadExactly(array, 0, 4);
		return (uint)(array[0] | (array[1] << 8) | (array[2] << 16) | (array[3] << 24));
	}
}
