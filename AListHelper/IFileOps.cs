using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public interface IFileOps
{
	Task<List<RemoteEntry>> TryListAsync(string path, CancellationToken ct = default(CancellationToken));

	Task<List<RemoteEntry>> ListAsync(string path, CancellationToken ct = default(CancellationToken));

	Task<bool> ExistsAsync(string path, CancellationToken ct = default(CancellationToken));

	Task<bool> TryRenameAsync(string path, string newName, CancellationToken ct = default(CancellationToken));

	Task<bool> TryDeleteAsync(string path, CancellationToken ct = default(CancellationToken));

	Task<bool> TryDeleteDirectoryAsync(string path, CancellationToken ct = default(CancellationToken));

	Task<bool> MoveItemAsync(RemoteEntry src, string parent, string newName, bool? quiet, CancellationToken ct = default(CancellationToken));
}
