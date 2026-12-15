using System.Security.Cryptography;

namespace DomanIchihime.Core;

public static class ModelStore
{
    public static async Task<byte[]> LoadAsync(HttpClient client, string path, bool download, Action<int>? progress,
        CancellationToken cancellation)
    {
        if (!download)
        {
            await using var local = File.OpenRead(path);
            return await ReadAsync(local, progress, cancellation).ConfigureAwait(false);
        }

        using var response = await client.GetAsync(
            "https://raw.githubusercontent.com/Lo017/DomanIchihime/957e7a4dde6bd12cd1d64a29c7925d9750c7f939/models/Mortal-S42/model.onnx",
            HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } size && size != SIZE)
            throw new InvalidDataException("下载的文件大小与指定版本不符。");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        var bytes = await ReadAsync(stream, progress, cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        Directory.CreateDirectory(new FileInfo(path).DirectoryName ?? throw new InvalidDataException("模型目录无效。"));
        await File.WriteAllBytesAsync(path, bytes, CancellationToken.None).ConfigureAwait(false);
        return bytes;
    }

    public static async Task<byte[]> ReadAsync(Stream stream, Action<int>? progress, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var data = GC.AllocateUninitializedArray<byte>(SIZE);
        var offset = 0;
        while (offset < data.Length)
        {
            var read = await stream.ReadAsync(data.AsMemory(offset), cancellation).ConfigureAwait(false);
            if (read == 0)
                throw new InvalidDataException("模型文件不完整。");
            offset += read;
            progress?.Invoke(offset);
        }

        if (await stream.ReadAsync(new byte[1], cancellation).ConfigureAwait(false) != 0)
            throw new InvalidDataException("模型文件超出指定大小。");
        return SHA256.HashData(data).AsSpan().SequenceEqual(Convert.FromHexString(
            "30381bf21389e2d25d3edf48fed11bf772336ef3daeee67d1bdae7fb9dd30cb4"))
            ? data
            : throw new InvalidDataException("模型 SHA-256 校验失败。");
    }

    #region 常量

    public const int SIZE = 43_673_425;

    #endregion
}
