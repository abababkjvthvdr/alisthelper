namespace AListHelper;

public sealed class QrMatrix
{
	private readonly bool[,] _modules;

	public int Size { get; }

	public int Version { get; }

	public int Mask { get; }

	public bool this[int x, int y] => x >= 0 && y >= 0 && x < Size && y < Size && _modules[y, x];

	internal QrMatrix(int version, bool[,] modules, int mask)
	{
		Version = version;
		Size = version * 4 + 17;
		_modules = modules;
		Mask = mask;
	}
}
