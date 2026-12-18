using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace AListHelper;

public static class KernelPassword
{
	public sealed class Result
	{
		public bool Ok { get; set; }

		public string Message { get; set; } = "";

		public string Username { get; set; } = "";
	}

	private const string StaticHashSalt = "https://github.com/alist-org/alist";

	public static string NewSalt()
	{
		byte[] array = new byte[16];
		using (RandomNumberGenerator randomNumberGenerator = RandomNumberGenerator.Create())
		{
			randomNumberGenerator.GetBytes(array);
		}
		StringBuilder stringBuilder = new StringBuilder(16);
		byte[] array2 = array;
		foreach (byte b in array2)
		{
			stringBuilder.Append("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"[b % "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".Length]);
		}
		return stringBuilder.ToString();
	}

	public static string StaticHash(string password)
	{
		return Sha256Hex(password + "-https://github.com/alist-org/alist");
	}

	public static string PwdHash(string password, string salt)
	{
		return Sha256Hex(StaticHash(password) + "-" + salt);
	}

	private static string Sha256Hex(string text)
	{
		byte[] array = SHA256.HashData(Encoding.UTF8.GetBytes(text));
		StringBuilder stringBuilder = new StringBuilder(64);
		byte[] array2 = array;
		foreach (byte b in array2)
		{
			stringBuilder.Append(b.ToString("x2"));
		}
		return stringBuilder.ToString();
	}

	public static Result SetPassword(string dbPath, string user, string password)
	{
		Result result = new Result();
		try
		{
			if (string.IsNullOrWhiteSpace(password))
			{
				result.Message = "新密码是空的";
				return result;
			}
			if (!File.Exists(dbPath))
			{
				result.Message = "数据库还不存在（内核尚未初始化）";
				return result;
			}
			user = (string.IsNullOrWhiteSpace(user) ? "admin" : user.Trim());
			using SqliteConnection sqliteConnection = new SqliteConnection("Data Source=" + dbPath + ";Pooling=False");
			sqliteConnection.Open();
			(long, string, string)? tuple = FindRow(sqliteConnection, user);
			if (!tuple.HasValue)
			{
				long num = InsertAdmin(sqliteConnection, user, password);
				if (num <= 0)
				{
					result.Message = "数据库里没有可写的管理员行";
					return result;
				}
				result.Ok = true;
				result.Username = user;
				result.Message = "库里原本没有管理员，已新建 " + user + "（权限全开）";
				return result;
			}
			string text = (string.IsNullOrWhiteSpace(tuple.Value.Item3) ? NewSalt() : tuple.Value.Item3);
			string value = PwdHash(password, text);
			string text2 = "";
			try
			{
				text2 = Bcrypt.HashPassword(password);
			}
			catch
			{
			}
			using SqliteCommand sqliteCommand = sqliteConnection.CreateCommand();
			sqliteCommand.CommandText = "\nUPDATE x_users\n   SET pwd_hash = $h, salt = $s, pwd_ts = $ts, role = 2, disabled = 0, permission = 65535" + ((text2.Length > 0) ? ", password = $pw" : "") + "\n WHERE id = $id";
			sqliteCommand.Parameters.AddWithValue("$h", value);
			sqliteCommand.Parameters.AddWithValue("$s", text);
			sqliteCommand.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
			if (text2.Length > 0)
			{
				sqliteCommand.Parameters.AddWithValue("$pw", text2);
			}
			sqliteCommand.Parameters.AddWithValue("$id", tuple.Value.Item1);
			int num2 = sqliteCommand.ExecuteNonQuery();
			result.Ok = num2 > 0;
			result.Username = tuple.Value.Item2;
			result.Message = ((num2 > 0) ? ("已把 " + tuple.Value.Item2 + " 的密码写进内核（sha256 双哈希，AList / OpenList 通用）") : "更新管理员密码失败（没有匹配到数据行）");
			return result;
		}
		catch (Exception ex)
		{
			result.Ok = false;
			result.Message = "写数据库失败：" + ex.Message;
			return result;
		}
	}

	private static (long Id, string Username, string Salt)? FindRow(SqliteConnection conn, string user)
	{
		using (SqliteCommand sqliteCommand = conn.CreateCommand())
		{
			sqliteCommand.CommandText = "SELECT id, username, salt FROM x_users WHERE username = $u COLLATE NOCASE ORDER BY id LIMIT 1";
			sqliteCommand.Parameters.AddWithValue("$u", user);
			using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
			if (sqliteDataReader.Read())
			{
				return (sqliteDataReader.GetInt64(0), sqliteDataReader.IsDBNull(1) ? user : sqliteDataReader.GetString(1), sqliteDataReader.IsDBNull(2) ? "" : sqliteDataReader.GetString(2));
			}
		}
		using (SqliteCommand sqliteCommand2 = conn.CreateCommand())
		{
			sqliteCommand2.CommandText = "SELECT id, username, salt FROM x_users WHERE username <> 'guest' ORDER BY role DESC, id LIMIT 1";
			using SqliteDataReader sqliteDataReader2 = sqliteCommand2.ExecuteReader();
			if (sqliteDataReader2.Read())
			{
				return (sqliteDataReader2.GetInt64(0), sqliteDataReader2.IsDBNull(1) ? user : sqliteDataReader2.GetString(1), sqliteDataReader2.IsDBNull(2) ? "" : sqliteDataReader2.GetString(2));
			}
		}
		return null;
	}

	private static long InsertAdmin(SqliteConnection conn, string user, string password)
	{
		string text = NewSalt();
		string value = PwdHash(password, text);
		string value2 = "";
		try
		{
			value2 = Bcrypt.HashPassword(password);
		}
		catch
		{
		}
		using SqliteCommand sqliteCommand = conn.CreateCommand();
		sqliteCommand.CommandText = "INSERT INTO x_users\n            (username, pwd_hash, pwd_ts, salt, password, base_path, role, disabled, permission, otp_secret, sso_id, authn, allow_ldap)\n            VALUES ($u, $h, $ts, $s, $pw, '/', 2, 0, -1, '', '', '[]', 1)";
		sqliteCommand.Parameters.AddWithValue("$u", user);
		sqliteCommand.Parameters.AddWithValue("$h", value);
		sqliteCommand.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
		sqliteCommand.Parameters.AddWithValue("$s", text);
		sqliteCommand.Parameters.AddWithValue("$pw", value2);
		sqliteCommand.ExecuteNonQuery();
		using SqliteCommand sqliteCommand2 = conn.CreateCommand();
		sqliteCommand2.CommandText = "SELECT last_insert_rowid()";
		return Convert.ToInt64(sqliteCommand2.ExecuteScalar() ?? ((object)0L));
	}

	public static (string Username, string Hash, string Salt)? Read(string dbPath)
	{
		try
		{
			if (!File.Exists(dbPath))
			{
				return null;
			}
			using SqliteConnection sqliteConnection = new SqliteConnection("Data Source=" + dbPath + ";Pooling=False");
			sqliteConnection.Open();
			using SqliteCommand sqliteCommand = sqliteConnection.CreateCommand();
			sqliteCommand.CommandText = "SELECT username, pwd_hash, salt FROM x_users WHERE username <> 'guest' ORDER BY role DESC, id LIMIT 1";
			using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
			if (sqliteDataReader.Read())
			{
				return (sqliteDataReader.IsDBNull(0) ? "" : sqliteDataReader.GetString(0), sqliteDataReader.IsDBNull(1) ? "" : sqliteDataReader.GetString(1), sqliteDataReader.IsDBNull(2) ? "" : sqliteDataReader.GetString(2));
			}
		}
		catch
		{
		}
		return null;
	}
}
