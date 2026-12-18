using System;
using System.Collections.Generic;
using System.Text;

namespace AListHelper;

public static class QrCodec
{
	public enum Ecc
	{
		Low,
		Medium,
		Quartile,
		High
	}

	private sealed class Segment
	{
		public bool IsNumeric;

		public int NumChars;

		public List<bool> Bits = new List<bool>();
	}

	private sealed class Builder
	{
		public readonly int Version;

		public readonly int Size;

		public readonly Ecc Ecl;

		public readonly bool[,] Modules;

		public readonly bool[,] IsFunction;

		public int Mask = -1;

		public Builder(int version, Ecc ecl)
		{
			Version = version;
			Size = version * 4 + 17;
			Ecl = ecl;
			Modules = new bool[Size, Size];
			IsFunction = new bool[Size, Size];
		}

		public void SetFunction(int x, int y, bool dark)
		{
			if (x >= 0 && y >= 0 && x < Size && y < Size)
			{
				Modules[y, x] = dark;
				IsFunction[y, x] = true;
			}
		}

		public void DrawFunctionPatterns()
		{
			for (int i = 0; i < Size; i++)
			{
				SetFunction(6, i, i % 2 == 0);
				SetFunction(i, 6, i % 2 == 0);
			}
			DrawFinder(3, 3);
			DrawFinder(Size - 4, 3);
			DrawFinder(3, Size - 4);
			int[] array = AlignmentPositions(Version, Size);
			int num = array.Length;
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < num; k++)
				{
					if ((j != 0 || k != 0) && (j != 0 || k != num - 1) && (j != num - 1 || k != 0))
					{
						DrawAlignment(array[j], array[k]);
					}
				}
			}
			DrawFormatBits(0);
			DrawVersionBits();
		}

		private void DrawFinder(int cx, int cy)
		{
			for (int i = -4; i <= 4; i++)
			{
				for (int j = -4; j <= 4; j++)
				{
					int num = Math.Max(Math.Abs(j), Math.Abs(i));
					SetFunction(cx + j, cy + i, num != 2 && num != 4);
				}
			}
		}

		private void DrawAlignment(int cx, int cy)
		{
			for (int i = -2; i <= 2; i++)
			{
				for (int j = -2; j <= 2; j++)
				{
					SetFunction(cx + j, cy + i, Math.Max(Math.Abs(j), Math.Abs(i)) != 1);
				}
			}
		}

		public void DrawFormatBits(int mask)
		{
			int num = (FormatBits(Ecl) << 3) | mask;
			int num2 = num;
			for (int i = 0; i < 10; i++)
			{
				num2 = (num2 << 1) ^ ((num2 >> 9) * 1335);
			}
			int x = ((num << 10) | num2) ^ 0x5412;
			for (int j = 0; j <= 5; j++)
			{
				SetFunction(8, j, GetBit(x, j));
			}
			SetFunction(8, 7, GetBit(x, 6));
			SetFunction(8, 8, GetBit(x, 7));
			SetFunction(7, 8, GetBit(x, 8));
			for (int k = 9; k < 15; k++)
			{
				SetFunction(14 - k, 8, GetBit(x, k));
			}
			for (int l = 0; l < 8; l++)
			{
				SetFunction(Size - 1 - l, 8, GetBit(x, l));
			}
			for (int m = 8; m < 15; m++)
			{
				SetFunction(8, Size - 15 + m, GetBit(x, m));
			}
			SetFunction(8, Size - 8, dark: true);
		}

		private void DrawVersionBits()
		{
			if (Version >= 7)
			{
				int num = Version;
				for (int i = 0; i < 12; i++)
				{
					num = (num << 1) ^ ((num >> 11) * 7973);
				}
				int x = (Version << 12) | num;
				for (int j = 0; j < 18; j++)
				{
					bool bit = GetBit(x, j);
					int num2 = Size - 11 + j % 3;
					int num3 = j / 3;
					SetFunction(num2, num3, bit);
					SetFunction(num3, num2, bit);
				}
			}
		}

		public void DrawCodewords(byte[] data)
		{
			int num = 0;
			for (int num2 = Size - 1; num2 >= 1; num2 -= 2)
			{
				if (num2 == 6)
				{
					num2 = 5;
				}
				for (int i = 0; i < Size; i++)
				{
					for (int j = 0; j < 2; j++)
					{
						int num3 = num2 - j;
						int num4 = ((((num2 + 1) & 2) == 0) ? (Size - 1 - i) : i);
						if (!IsFunction[num4, num3] && num < data.Length * 8)
						{
							Modules[num4, num3] = GetBit(data[num >> 3], 7 - (num & 7));
							num++;
						}
					}
				}
			}
		}

		public void ApplyMask(int mask)
		{
			for (int i = 0; i < Size; i++)
			{
				for (int j = 0; j < Size; j++)
				{
					if (!IsFunction[i, j] && MaskBit(mask, j, i))
					{
						Modules[i, j] = !Modules[i, j];
					}
				}
			}
		}

		public int PenaltyScore()
		{
			int num = 0;
			for (int i = 0; i < Size; i++)
			{
				bool flag = false;
				int num2 = 0;
				int[] array = new int[7];
				for (int j = 0; j < Size; j++)
				{
					if (Modules[i, j] == flag)
					{
						num2++;
						if (num2 == 5)
						{
							num += 3;
						}
						else if (num2 > 5)
						{
							num++;
						}
					}
					else
					{
						AddHistory(num2, array);
						if (!flag)
						{
							num += CountPatterns(array) * 40;
						}
						flag = Modules[i, j];
						num2 = 1;
					}
				}
				num += TerminateAndCount(flag, num2, array) * 40;
			}
			for (int k = 0; k < Size; k++)
			{
				bool flag2 = false;
				int num3 = 0;
				int[] array2 = new int[7];
				for (int l = 0; l < Size; l++)
				{
					if (Modules[l, k] == flag2)
					{
						num3++;
						if (num3 == 5)
						{
							num += 3;
						}
						else if (num3 > 5)
						{
							num++;
						}
					}
					else
					{
						AddHistory(num3, array2);
						if (!flag2)
						{
							num += CountPatterns(array2) * 40;
						}
						flag2 = Modules[l, k];
						num3 = 1;
					}
				}
				num += TerminateAndCount(flag2, num3, array2) * 40;
			}
			for (int m = 0; m < Size - 1; m++)
			{
				for (int n = 0; n < Size - 1; n++)
				{
					if (Modules[m, n] == Modules[m, n + 1] && Modules[m, n + 1] == Modules[m + 1, n] && Modules[m + 1, n] == Modules[m + 1, n + 1])
					{
						num += 3;
					}
				}
			}
			int num4 = 0;
			for (int num5 = 0; num5 < Size; num5++)
			{
				for (int num6 = 0; num6 < Size; num6++)
				{
					if (Modules[num5, num6])
					{
						num4++;
					}
				}
			}
			int num7 = Size * Size;
			int num8 = (Math.Abs(num4 * 20 - num7 * 10) + num7 - 1) / num7 - 1;
			return num + num8 * 10;
		}

		private void AddHistory(int runLength, int[] history)
		{
			if (history[0] == 0)
			{
				runLength += Size;
			}
			for (int num = 6; num >= 1; num--)
			{
				history[num] = history[num - 1];
			}
			history[0] = runLength;
		}

		private static int CountPatterns(int[] h)
		{
			int num = h[1];
			bool flag = num > 0 && h[2] == num && h[3] == num * 3 && h[4] == num && h[5] == num;
			return ((flag && h[0] >= num * 4 && h[6] >= num) ? 1 : 0) + ((flag && h[6] >= num * 4 && h[0] >= num) ? 1 : 0);
		}

		private int TerminateAndCount(bool currentRunColor, int currentRunLength, int[] history)
		{
			if (currentRunColor)
			{
				AddHistory(currentRunLength, history);
				currentRunLength = 0;
			}
			currentRunLength += Size;
			AddHistory(currentRunLength, history);
			return CountPatterns(history);
		}
	}

	private const int MinVersion = 1;

	private const int MaxVersion = 40;

	private const int PenaltyN1 = 3;

	private const int PenaltyN2 = 3;

	private const int PenaltyN3 = 40;

	private const int PenaltyN4 = 10;

	private static readonly int[][] EccCodewordsPerBlock = new int[4][]
	{
		new int[41]
		{
			-1, 7, 10, 15, 20, 26, 18, 20, 24, 30,
			18, 20, 24, 26, 30, 22, 24, 28, 30, 28,
			28, 28, 28, 30, 30, 26, 28, 30, 30, 30,
			30, 30, 30, 30, 30, 30, 30, 30, 30, 30,
			30
		},
		new int[41]
		{
			-1, 10, 16, 26, 18, 24, 16, 18, 22, 22,
			26, 30, 22, 22, 24, 24, 28, 28, 26, 26,
			26, 26, 28, 28, 28, 28, 28, 28, 28, 28,
			28, 28, 28, 28, 28, 28, 28, 28, 28, 28,
			28
		},
		new int[41]
		{
			-1, 13, 22, 18, 26, 18, 24, 18, 22, 20,
			24, 28, 26, 24, 20, 30, 24, 28, 28, 26,
			30, 28, 30, 30, 30, 30, 28, 30, 30, 30,
			30, 30, 30, 30, 30, 30, 30, 30, 30, 30,
			30
		},
		new int[41]
		{
			-1, 17, 28, 22, 16, 22, 28, 26, 26, 24,
			28, 24, 28, 22, 24, 24, 30, 28, 28, 26,
			28, 30, 24, 30, 30, 30, 30, 30, 30, 30,
			30, 30, 30, 30, 30, 30, 30, 30, 30, 30,
			30
		}
	};

	private static readonly int[][] NumErrorCorrectionBlocks = new int[4][]
	{
		new int[41]
		{
			-1, 1, 1, 1, 1, 1, 2, 2, 2, 2,
			4, 4, 4, 4, 4, 6, 6, 6, 6, 7,
			8, 8, 9, 9, 10, 12, 12, 12, 13, 14,
			15, 16, 17, 18, 19, 19, 20, 21, 22, 24,
			25
		},
		new int[41]
		{
			-1, 1, 1, 1, 2, 2, 4, 4, 4, 5,
			5, 5, 8, 9, 9, 10, 10, 11, 13, 14,
			16, 17, 17, 18, 20, 21, 23, 25, 26, 28,
			29, 31, 33, 35, 37, 38, 40, 43, 45, 47,
			49
		},
		new int[41]
		{
			-1, 1, 1, 2, 2, 4, 4, 6, 6, 8,
			8, 8, 10, 12, 16, 12, 17, 16, 18, 21,
			20, 23, 23, 25, 27, 29, 34, 34, 35, 38,
			40, 43, 45, 48, 51, 53, 56, 59, 62, 65,
			68
		},
		new int[41]
		{
			-1, 1, 1, 2, 4, 4, 4, 5, 6, 8,
			8, 11, 11, 16, 16, 18, 16, 19, 21, 25,
			25, 25, 34, 30, 32, 35, 37, 40, 42, 45,
			48, 51, 54, 57, 60, 63, 66, 70, 74, 77,
			81
		}
	};

	private static int FormatBits(Ecc ecc)
	{
		return ecc switch
		{
			Ecc.Low => 1, 
			Ecc.Medium => 0, 
			Ecc.Quartile => 3, 
			_ => 2, 
		};
	}

	public static QrMatrix Encode(string text, Ecc ecc = Ecc.Medium)
	{
		List<Segment> segs = MakeSegments(text ?? "");
		return EncodeSegments(segs, ecc);
	}

	private static List<Segment> MakeSegments(string text)
	{
		bool flag = text.Length > 0;
		foreach (char c in text)
		{
			if (c < '0' || c > '9')
			{
				flag = false;
				break;
			}
		}
		Segment segment = new Segment
		{
			IsNumeric = flag,
			NumChars = text.Length
		};
		if (flag)
		{
			for (int j = 0; j < text.Length; j += 3)
			{
				int num = Math.Min(3, text.Length - j);
				AppendBits(segment.Bits, int.Parse(text.Substring(j, num)), num switch
				{
					2 => 7, 
					3 => 10, 
					_ => 4, 
				});
			}
		}
		else
		{
			byte[] bytes = Encoding.UTF8.GetBytes(text);
			segment.NumChars = bytes.Length;
			byte[] array = bytes;
			foreach (byte val in array)
			{
				AppendBits(segment.Bits, val, 8);
			}
		}
		return new List<Segment> { segment };
	}

	private static int NumCharCountBits(bool numeric, int version)
	{
		int result;
		if (numeric)
		{
			if (version <= 9)
			{
				result = 10;
			}
			else
			{
				result = ((version <= 26) ? 12 : 14);
			}
		}
		else
		{
			result = ((version <= 9) ? 8 : 16);
		}
		return result;
	}

	private static int TotalBits(List<Segment> segs, int version)
	{
		int num = 0;
		foreach (Segment seg in segs)
		{
			int num2 = NumCharCountBits(seg.IsNumeric, version);
			if (seg.NumChars >= 1 << num2)
			{
				return -1;
			}
			num += 4 + num2 + seg.Bits.Count;
		}
		return num;
	}

	private static QrMatrix EncodeSegments(List<Segment> segs, Ecc ecc)
	{
		int i = 1;
		int num = -1;
		for (; i <= 40; i++)
		{
			int num2 = NumDataCodewords(i, ecc) * 8;
			num = TotalBits(segs, i);
			if (num >= 0 && num <= num2)
			{
				break;
			}
			if (i == 40)
			{
				throw new ArgumentException("内容太长，二维码放不下（可改用扫码登录或缩短内容）");
			}
		}
		List<bool> list = new List<bool>();
		foreach (Segment seg in segs)
		{
			AppendBits(list, seg.IsNumeric ? 1 : 4, 4);
			AppendBits(list, seg.NumChars, NumCharCountBits(seg.IsNumeric, i));
			list.AddRange(seg.Bits);
		}
		int num3 = NumDataCodewords(i, ecc) * 8;
		AppendBits(list, 0, Math.Min(4, num3 - list.Count));
		AppendBits(list, 0, (8 - list.Count % 8) % 8);
		int num4 = 236;
		while (list.Count < num3)
		{
			AppendBits(list, num4, 8);
			num4 ^= 0xFD;
		}
		byte[] array = new byte[list.Count / 8];
		for (int j = 0; j < list.Count; j++)
		{
			if (list[j])
			{
				array[j >> 3] |= (byte)(1 << 7 - (j & 7));
			}
		}
		return Build(i, ecc, array);
	}

	private static void AppendBits(List<bool> bb, int val, int len)
	{
		for (int num = len - 1; num >= 0; num--)
		{
			bb.Add(((val >> num) & 1) != 0);
		}
	}

	private static QrMatrix Build(int version, Ecc ecc, byte[] dataCodewords)
	{
		Builder builder = new Builder(version, ecc);
		builder.DrawFunctionPatterns();
		byte[] data = AddEccAndInterleave(version, ecc, dataCodewords);
		builder.DrawCodewords(data);
		int num = int.MaxValue;
		int mask = 0;
		for (int i = 0; i < 8; i++)
		{
			builder.ApplyMask(i);
			builder.DrawFormatBits(i);
			int num2 = builder.PenaltyScore();
			if (num2 < num)
			{
				mask = i;
				num = num2;
			}
			builder.ApplyMask(i);
		}
		builder.Mask = mask;
		builder.ApplyMask(mask);
		builder.DrawFormatBits(mask);
		return new QrMatrix(version, builder.Modules, mask);
	}

	private static byte[] AddEccAndInterleave(int version, Ecc ecl, byte[] data)
	{
		int num = NumErrorCorrectionBlocks[(int)ecl][version];
		int num2 = EccCodewordsPerBlock[(int)ecl][version];
		int num3 = NumRawDataModules(version) / 8;
		int num4 = num - num3 % num;
		int num5 = num3 / num;
		byte[] divisor = ReedSolomonComputeDivisor(num2);
		List<byte[]> list = new List<byte[]>();
		int num6 = 0;
		for (int i = 0; i < num; i++)
		{
			int num7 = num5 - num2 + ((i >= num4) ? 1 : 0);
			byte[] array = new byte[num7];
			Array.Copy(data, num6, array, 0, num7);
			num6 += num7;
			byte[] sourceArray = ReedSolomonComputeRemainder(array, divisor);
			byte[] array2 = new byte[num7 + ((i < num4) ? 1 : 0) + num2];
			Array.Copy(array, 0, array2, 0, num7);
			Array.Copy(sourceArray, 0, array2, num7 + ((i < num4) ? 1 : 0), num2);
			list.Add(array2);
		}
		List<byte> list2 = new List<byte>(num3);
		int num8 = list[0].Length;
		for (int j = 0; j < num8; j++)
		{
			for (int k = 0; k < list.Count; k++)
			{
				if (j != num5 - num2 || k >= num4)
				{
					list2.Add(list[k][j]);
				}
			}
		}
		return list2.ToArray();
	}

	private static bool GetBit(int x, int i)
	{
		return ((x >> i) & 1) != 0;
	}

	private static bool MaskBit(int mask, int x, int y)
	{
		return mask switch
		{
			0 => (x + y) % 2 == 0, 
			1 => y % 2 == 0, 
			2 => x % 3 == 0, 
			3 => (x + y) % 3 == 0, 
			4 => (x / 3 + y / 2) % 2 == 0, 
			5 => x * y % 2 + x * y % 3 == 0, 
			6 => (x * y % 2 + x * y % 3) % 2 == 0, 
			_ => ((x + y) % 2 + x * y % 3) % 2 == 0, 
		};
	}

	private static int[] AlignmentPositions(int version, int size)
	{
		if (version == 1)
		{
			return Array.Empty<int>();
		}
		int num = version / 7 + 2;
		int num2 = (version * 8 + num * 3 + 5) / (num * 4 - 4) * 2;
		int[] array = new int[num];
		array[0] = 6;
		for (int i = 1; i < num; i++)
		{
			array[i] = size - 7 - (num - 1 - i) * num2;
		}
		return array;
	}

	private static int NumRawDataModules(int ver)
	{
		int num = (16 * ver + 128) * ver + 64;
		if (ver >= 2)
		{
			int num2 = ver / 7 + 2;
			num -= (25 * num2 - 10) * num2 - 55;
			if (ver >= 7)
			{
				num -= 36;
			}
		}
		return num;
	}

	private static int NumDataCodewords(int ver, Ecc ecl)
	{
		return NumRawDataModules(ver) / 8 - EccCodewordsPerBlock[(int)ecl][ver] * NumErrorCorrectionBlocks[(int)ecl][ver];
	}

	private static byte[] ReedSolomonComputeDivisor(int degree)
	{
		byte[] array = new byte[degree];
		array[degree - 1] = 1;
		int num = 1;
		for (int i = 0; i < degree; i++)
		{
			for (int j = 0; j < degree; j++)
			{
				array[j] = ReedSolomonMultiply(array[j], num);
				if (j + 1 < degree)
				{
					array[j] ^= array[j + 1];
				}
			}
			num = ReedSolomonMultiply(num, 2);
		}
		return array;
	}

	private static byte[] ReedSolomonComputeRemainder(byte[] data, byte[] divisor)
	{
		byte[] array = new byte[divisor.Length];
		foreach (byte b in data)
		{
			byte y = (byte)(b ^ array[0]);
			Array.Copy(array, 1, array, 0, array.Length - 1);
			array[^1] = 0;
			for (int j = 0; j < array.Length; j++)
			{
				array[j] ^= ReedSolomonMultiply(divisor[j], y);
			}
		}
		return array;
	}

	private static byte ReedSolomonMultiply(int x, int y)
	{
		int num = 0;
		for (int num2 = 7; num2 >= 0; num2--)
		{
			num = (num << 1) ^ ((num >> 7) * 285);
			num ^= ((y >> num2) & 1) * x;
		}
		return (byte)num;
	}
}
