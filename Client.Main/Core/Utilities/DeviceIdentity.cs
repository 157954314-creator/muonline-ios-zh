using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Client.Main.Core.Utilities
{
    /// <summary>
    /// Provides a stable, sanitized per-device identifier (16-24 lowercase hex chars)
    /// used to enforce the per-phone 3-account offline leveling limit.
    /// On Android, MainActivity feeds Settings.Secure.AndroidId so the fingerprint persists
    /// even across reinstalls or app clones on the same device.
    /// </summary>
    public static class DeviceIdentity
    {
        private static readonly object s_lock = new();
        private static string s_platformRawId;
        private static string s_cachedDeviceId;

        /// <summary>
        /// Supplies a platform hardware identifier (e.g. Android ANDROID_ID) prior to game login.
        /// </summary>
        public static void SetPlatformHardwareId(string rawHardwareId)
        {
            if (string.IsNullOrWhiteSpace(rawHardwareId))
                return;

            lock (s_lock)
            {
                s_platformRawId = rawHardwareId.Trim();
                s_cachedDeviceId = ComputeStableHash("hw:" + s_platformRawId);
            }
        }

        /// <summary>
        /// Gets the stable device identifier for this phone / PC.
        /// </summary>
        public static string GetDeviceId()
        {
            lock (s_lock)
            {
                if (!string.IsNullOrEmpty(s_cachedDeviceId))
                    return s_cachedDeviceId;

                if (!string.IsNullOrEmpty(s_platformRawId))
                {
                    s_cachedDeviceId = ComputeStableHash("hw:" + s_platformRawId);
                    return s_cachedDeviceId;
                }

                string path = GetFallbackFilePath();
                try
                {
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    {
                        string existing = File.ReadAllText(path).Trim();
                        if (existing.Length >= 8 && existing.Length <= 48)
                        {
                            s_cachedDeviceId = existing.ToLowerInvariant();
                            return s_cachedDeviceId;
                        }
                    }
                }
                catch
                {
                    // Fall through to generate a new ID.
                }

                string generated = ComputeStableHash("guid:" + Guid.NewGuid().ToString("N") + ":" + Environment.MachineName);
                try
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        string dir = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(dir))
                            Directory.CreateDirectory(dir);
                        File.WriteAllText(path, generated, Encoding.ASCII);
                    }
                }
                catch
                {
                    // Non-fatal if storage is read-only.
                }

                s_cachedDeviceId = generated;
                return s_cachedDeviceId;
            }
        }

        private static string GetFallbackFilePath()
        {
            try
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(root))
                    root = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
                if (string.IsNullOrWhiteSpace(root))
                    root = AppContext.BaseDirectory;
                return Path.Combine(root, "MuMono", "device_id.txt");
            }
            catch
            {
                return null;
            }
        }

        private static string ComputeStableHash(string input)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(hash, 0, 10).ToLowerInvariant(); // 20 hex chars
        }
    }
}
