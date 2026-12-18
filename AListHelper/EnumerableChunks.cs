using System;
using System.Collections.Generic;
using System.Linq;

namespace AListHelper;

internal static class EnumerableChunks
{
	public static IEnumerable<List<T>> Chunk<T>(this IReadOnlyList<T> source, int size)
	{
		if (size <= 0)
		{
			yield return source.ToList();
			yield break;
		}
		for (int i = 0; i < source.Count; i += size)
		{
			yield return source.Skip(i).Take(Math.Min(size, source.Count - i)).ToList();
		}
	}
}
