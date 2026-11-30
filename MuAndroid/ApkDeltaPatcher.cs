#nullable enable
using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MuAndroid
{
    /// <summary>
    /// Streaming pure-C# binary delta applier (format: MUDELTA1 + Brotli) for Android APKs.
    /// Reconstructs the exact byte-for-byte signed target APK from the installed base APK
    /// while verifying both source and target SHA-256 hashes.
    /// </summary>
    internal static class ApkDeltaPatcher
    {
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("MUDELTA1");
        private const byte OpEof = 0x00;
        private const byte OpCopy = 0x01;
        private const byte OpAdd = 0x02;

        public static bool TryApply(
            string sourceApkPath,
            string patchPath,
            string targetApkPath,
            string? expectedTargetSha256Hex,
            Action<long, long>? onProgress,
            CancellationToken ct,
            out string error)
        {
            error = string.Empty;
            try
            {
                if (!File.Exists(sourceApkPath))
                {
                    error = "Installed base APK not accessible.";
                    return false;
                }

                using var patchFile = new FileStream(patchPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
                Span<byte> header = stackalloc byte[8 + 8 + 32 + 32];
                patchFile.ReadExactly(header);

                if (!header[..8].SequenceEqual(Magic))
                {
                    error = "Invalid delta magic header.";
                    return false;
                }

                long targetSize = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(8, 8));
                byte[] expectedSourceSha = header.Slice(16, 32).ToArray();
                byte[] expectedTargetSha = header.Slice(48, 32).ToArray();

                if (targetSize <= 0 || targetSize > 512L * 1024 * 1024)
                {
                    error = $"Invalid target size: {targetSize}";
                    return false;
                }

                // Verify installed base APK matches the exact source APK used to build the patch.
                byte[] actualSourceSha = ComputeFileSha256Bytes(sourceApkPath, ct);
                if (!actualSourceSha.AsSpan().SequenceEqual(expectedSourceSha))
                {
                    error = "Installed base APK hash does not match delta source.";
                    return false;
                }

                using var sourceStream = new FileStream(sourceApkPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
                using var brotli = new BrotliStream(patchFile, CompressionMode.Decompress, leaveOpen: true);
                using var targetStream = new FileStream(targetApkPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
                using var targetHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

                byte[] buffer = new byte[65536];
                long written = 0;
                long lastReport = 0;

                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    int op = brotli.ReadByte();
                    if (op < 0 || op == OpEof)
                        break;

                    if (op == OpCopy)
                    {
                        ulong srcOffset = ReadVarUInt64(brotli);
                        uint length = (uint)ReadVarUInt64(brotli);
                        if ((long)srcOffset < 0 || (long)srcOffset + length > sourceStream.Length)
                        {
                            error = "Delta copy out of source bounds.";
                            return false;
                        }

                        sourceStream.Seek((long)srcOffset, SeekOrigin.Begin);
                        uint remaining = length;
                        while (remaining > 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            int toRead = (int)Math.Min(remaining, (uint)buffer.Length);
                            sourceStream.ReadExactly(buffer, 0, toRead);
                            targetStream.Write(buffer, 0, toRead);
                            targetHasher.AppendData(buffer, 0, toRead);
                            remaining -= (uint)toRead;
                            written += toRead;
                        }
                    }
                    else if (op == OpAdd)
                    {
                        uint length = (uint)ReadVarUInt64(brotli);
                        uint remaining = length;
                        while (remaining > 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            int toRead = (int)Math.Min(remaining, (uint)buffer.Length);
                            brotli.ReadExactly(buffer, 0, toRead);
                            targetStream.Write(buffer, 0, toRead);
                            targetHasher.AppendData(buffer, 0, toRead);
                            remaining -= (uint)toRead;
                            written += toRead;
                        }
                    }
                    else
                    {
                        error = $"Unknown delta opcode: 0x{op:X2}";
                        return false;
                    }

                    if (onProgress != null && written - lastReport >= 512 * 1024)
                    {
                        lastReport = written;
                        onProgress(written, targetSize);
                    }
                }

                targetStream.Flush();
                if (written != targetSize)
                {
                    error = $"Reconstructed size mismatch: got {written}, expected {targetSize}.";
                    return false;
                }

                byte[] actualTargetSha = targetHasher.GetHashAndReset();
                if (!actualTargetSha.AsSpan().SequenceEqual(expectedTargetSha))
                {
                    error = "Reconstructed APK SHA-256 mismatch against patch header.";
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(expectedTargetSha256Hex))
                {
                    string actualHex = Convert.ToHexString(actualTargetSha);
                    if (!string.Equals(actualHex, expectedTargetSha256Hex.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        error = "Reconstructed APK SHA-256 mismatch against version manifest.";
                        return false;
                    }
                }

                onProgress?.Invoke(targetSize, targetSize);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static byte[] ComputeFileSha256Bytes(string path, CancellationToken ct)
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
            byte[] buf = new byte[65536];
            int n;
            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                sha.AppendData(buf, 0, n);
            }
            return sha.GetHashAndReset();
        }

        private static ulong ReadVarUInt64(Stream s)
        {
            ulong value = 0;
            int shift = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0)
                    throw new EndOfStreamException("Unexpected EOF reading varint.");
                value |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    return value;
                shift += 7;
                if (shift > 63)
                    throw new InvalidDataException("Varint overflow.");
            }
        }
    }
}
