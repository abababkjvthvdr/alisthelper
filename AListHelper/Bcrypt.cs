using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace AListHelper;

public static class Bcrypt
{
	private sealed class BlowfishState
	{
		public readonly uint[] P = new uint[18];

		public readonly uint[] S = new uint[1024];
	}

	private const string Alphabet = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

	private const int BlowfishRounds = 16;

	private static readonly uint[] Magic = new uint[6] { 1332899944u, 1700884034u, 1701343084u, 1684370003u, 1668446532u, 1869963892u };

	private static uint[] Orgs => BlowfishTables.Words;

	public static string HashPassword(string password, int cost = 10)
	{
		byte[] array = new byte[16];
		using (RandomNumberGenerator randomNumberGenerator = RandomNumberGenerator.Create())
		{
			randomNumberGenerator.GetBytes(array);
		}
		return HashPassword(password, cost, array);
	}

	public static string HashPassword(string password, int cost, byte[] salt)
	{
		if (salt == null || salt.Length != 16)
		{
			throw new ArgumentException("salt 必须是 16 字节");
		}
		if (cost < 4 || cost > 31)
		{
			throw new ArgumentException("cost 必须在 4–31 之间");
		}
		byte[] bytes = Encoding.UTF8.GetBytes(password + "\0");
		BlowfishState state = new BlowfishState();
		uint[] array = (uint[])Magic.Clone();
		CryptRaw(state, bytes, salt, 1 << cost, array);
		byte[] array2 = new byte[24];
		for (int i = 0; i < 6; i++)
		{
			array2[i * 4] = (byte)(array[i] >> 24);
			array2[i * 4 + 1] = (byte)(array[i] >> 16);
			array2[i * 4 + 2] = (byte)(array[i] >> 8);
			array2[i * 4 + 3] = (byte)array[i];
		}
		byte[] array3 = new byte[23];
		Array.Copy(array2, array3, 23);
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("$2a$");
		stringBuilder.Append(cost.ToString("00"));
		stringBuilder.Append('$');
		stringBuilder.Append(EncodeBase64(salt, salt.Length));
		stringBuilder.Append(EncodeBase64(array3, array3.Length));
		return stringBuilder.ToString();
	}

	public static bool Verify(string password, string hash)
	{
		if (string.IsNullOrEmpty(hash) || hash.Length < 29)
		{
			return false;
		}
		if (hash[0] != '$')
		{
			return false;
		}
		string text = hash.Substring(1, 2);
		if (text != "2a" && text != "2b" && text != "2y" && text != "2x")
		{
			return false;
		}
		if (hash[3] != '$')
		{
			return false;
		}
		if (!int.TryParse(hash.Substring(4, 2), out var result))
		{
			return false;
		}
		if (result < 4 || result > 31)
		{
			return false;
		}
		string text2 = hash.Substring(7);
		if (text2.Length < 53)
		{
			return false;
		}
		string s = text2.Substring(0, 22);
		string s2 = text2.Substring(22, 31);
		byte[] array = DecodeBase64(s, 16);
		if (array == null)
		{
			return false;
		}
		string text3;
		try
		{
			text3 = HashPassword(password, result, array);
		}
		catch
		{
			return false;
		}
		string s3 = text3.Substring(text3.Length - 31);
		return SlowEquals(Encoding.UTF8.GetBytes(s3), Encoding.UTF8.GetBytes(s2));
	}

	private static bool SlowEquals(byte[] a, byte[] b)
	{
		uint num = (uint)(a.Length ^ b.Length);
		for (int i = 0; i < a.Length && i < b.Length; i++)
		{
			num |= (uint)(a[i] ^ b[i]);
		}
		return num == 0;
	}

	private static void CryptRaw(BlowfishState state, byte[] password, byte[] salt, int rounds, uint[] cdata)
	{
		InitKey(state);
		EksKey(state, salt, password);
		for (int i = 0; i < rounds; i++)
		{
			Key(state, password);
			Key(state, salt);
		}
		for (int j = 0; j < 64; j++)
		{
			for (int k = 0; k < cdata.Length; k += 2)
			{
				Encipher(state, cdata, k);
			}
		}
	}

	private static void InitKey(BlowfishState state)
	{
		uint[] orgs = Orgs;
		Array.Copy(orgs, 0, state.P, 0, 18);
		Array.Copy(orgs, 18, state.S, 0, 1024);
	}

	private static void Key(BlowfishState state, byte[] key)
	{
		int offset = 0;
		for (int i = 0; i < 18; i++)
		{
			state.P[i] ^= StreamToWord(key, ref offset);
		}
		uint[] array = new uint[2];
		for (int j = 0; j < 18; j += 2)
		{
			Encipher(state, array, 0);
			state.P[j] = array[0];
			state.P[j + 1] = array[1];
		}
		for (int k = 0; k < 1024; k += 2)
		{
			Encipher(state, array, 0);
			state.S[k] = array[0];
			state.S[k + 1] = array[1];
		}
	}

	private static void EksKey(BlowfishState state, byte[] data, byte[] key)
	{
		int offset = 0;
		for (int i = 0; i < 18; i++)
		{
			state.P[i] ^= StreamToWord(key, ref offset);
		}
		int offset2 = 0;
		uint[] array = new uint[2];
		for (int j = 0; j < 18; j += 2)
		{
			array[0] ^= StreamToWord(data, ref offset2);
			array[1] ^= StreamToWord(data, ref offset2);
			Encipher(state, array, 0);
			state.P[j] = array[0];
			state.P[j + 1] = array[1];
		}
		for (int k = 0; k < 1024; k += 2)
		{
			array[0] ^= StreamToWord(data, ref offset2);
			array[1] ^= StreamToWord(data, ref offset2);
			Encipher(state, array, 0);
			state.S[k] = array[0];
			state.S[k + 1] = array[1];
		}
	}

	private static void Encipher(BlowfishState state, uint[] lr, int off)
	{
		uint[] s = state.S;
		uint[] p = state.P;
		uint num = lr[off];
		uint num2 = lr[off + 1];
		num ^= p[0];
		int num3 = 0;
		while (num3 <= 14)
		{
			uint num4 = s[(num >> 24) & 0xFF];
			num4 += s[0x100 | ((num >> 16) & 0xFF)];
			num4 ^= s[0x200 | ((num >> 8) & 0xFF)];
			num4 += s[0x300 | (num & 0xFF)];
			num2 ^= num4 ^ p[++num3];
			num4 = s[(num2 >> 24) & 0xFF];
			num4 += s[0x100 | ((num2 >> 16) & 0xFF)];
			num4 ^= s[0x200 | ((num2 >> 8) & 0xFF)];
			num4 += s[0x300 | (num2 & 0xFF)];
			num ^= num4 ^ p[++num3];
		}
		lr[off] = num2 ^ p[17];
		lr[off + 1] = num;
	}

	private static uint StreamToWord(byte[] data, ref int offset)
	{
		uint num = 0u;
		if (data.Length == 0)
		{
			return 0u;
		}
		for (int i = 0; i < 4; i++)
		{
			num = (num << 8) | data[offset];
			offset = (offset + 1) % data.Length;
		}
		return num;
	}

	private static string EncodeBase64(byte[] data, int len)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		while (num < len)
		{
			int num2 = data[num++] & 0xFF;
			stringBuilder.Append("./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"[(num2 >> 2) & 0x3F]);
			num2 = (num2 & 3) << 4;
			if (num >= len)
			{
				stringBuilder.Append("./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"[num2 & 0x3F]);
				break;
			}
			int num3 = data[num++] & 0xFF;
			num2 |= (num3 >> 4) & 0xF;
			stringBuilder.Append("./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"[num2 & 0x3F]);
			num2 = (num3 & 0xF) << 2;
			if (num >= len)
			{
				stringBuilder.Append("./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"[num2 & 0x3F]);
				break;
			}
			int num4 = data[num++] & 0xFF;
			num2 |= (num4 >> 6) & 3;
			stringBuilder.Append("./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"[num2 & 0x3F]);
			stringBuilder.Append("./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"[num4 & 0x3F]);
		}
		return stringBuilder.ToString();
	}

	private static byte[]? DecodeBase64(string s, int maxLen)
	{
		List<byte> list = new List<byte>(maxLen);
		int num = 0;
		while (num < s.Length - 1 && list.Count < maxLen)
		{
			int num2 = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".IndexOf(s[num++]);
			int num3 = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".IndexOf(s[num++]);
			if (num2 < 0 || num3 < 0)
			{
				return null;
			}
			list.Add((byte)((num2 << 2) | ((num3 & 0x30) >> 4)));
			if (list.Count >= maxLen || num >= s.Length)
			{
				break;
			}
			int num4 = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".IndexOf(s[num++]);
			if (num4 < 0)
			{
				return null;
			}
			list.Add((byte)(((num3 & 0xF) << 4) | ((num4 & 0x3C) >> 2)));
			if (list.Count >= maxLen || num >= s.Length)
			{
				break;
			}
			int num5 = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".IndexOf(s[num++]);
			if (num5 < 0)
			{
				return null;
			}
			list.Add((byte)(((num4 & 3) << 6) | num5));
		}
		return list.ToArray();
	}
}
