using System;
using System.Globalization;

namespace Client.Main.Controls.UI.Game.XShop
{
    /// <summary>
    /// Live client-side snapshot of the account's X-Shop points balance, timed offline-leveling
    /// card status, and current phone offline-account usage (updated via silent server sync lines).
    /// </summary>
    public static class XShopState
    {
        private static readonly object s_lock = new();
        private static int s_points;
        private static int s_boundPoints;
        private static long s_offLevelBaseSeconds;
        private static DateTime s_offLevelSyncedUtc = DateTime.MinValue;
        private static int s_deviceUsed;
        private static int s_deviceLimit = 3;
        private static bool s_hasSynced;
        private static string s_lastNotice;
        private static bool s_lastNoticeOk = true;
        private static DateTime s_lastNoticeUtc = DateTime.MinValue;
        private static int s_noticeSequence;
        private static int s_inventoryExtensions = -1;
        private static int s_vaultExtended = -1;

        public static int NoticeSequence
        {
            get { lock (s_lock) return s_noticeSequence; }
        }

        public static bool LastNoticeOk
        {
            get { lock (s_lock) return s_lastNoticeOk; }
        }

        public static bool HasSynced
        {
            get { lock (s_lock) return s_hasSynced; }
        }

        public static int Points
        {
            get { lock (s_lock) return s_points; }
        }

        public static int BoundPoints
        {
            get { lock (s_lock) return s_boundPoints; }
        }

        public static int TotalXShopPoints
        {
            get { lock (s_lock) return s_points + s_boundPoints; }
        }

        public static int DeviceUsed
        {
            get { lock (s_lock) return s_deviceUsed; }
        }

        public static int DeviceLimit
        {
            get { lock (s_lock) return s_deviceLimit; }
        }

        public static long RemainingOffLevelSeconds
        {
            get
            {
                lock (s_lock)
                {
                    if (s_offLevelBaseSeconds <= 0 || s_offLevelSyncedUtc == DateTime.MinValue)
                        return 0;
                    long elapsed = (long)(DateTime.UtcNow - s_offLevelSyncedUtc).TotalSeconds;
                    return Math.Max(0, s_offLevelBaseSeconds - Math.Max(0, elapsed));
                }
            }
        }

        public static bool IsOffLevelActive => RemainingOffLevelSeconds > 0;

        public static (string Text, bool Ok, bool Recent) GetRecentNotice()
        {
            lock (s_lock)
            {
                bool recent = !string.IsNullOrEmpty(s_lastNotice) && (DateTime.UtcNow - s_lastNoticeUtc).TotalSeconds <= 12;
                return (s_lastNotice ?? string.Empty, s_lastNoticeOk, recent);
            }
        }

        public static void Reset()
        {
            lock (s_lock)
            {
                s_points = 0;
                s_boundPoints = 0;
                s_offLevelBaseSeconds = 0;
                s_offLevelSyncedUtc = DateTime.MinValue;
                s_deviceUsed = 0;
                s_deviceLimit = 3;
                s_hasSynced = false;
                s_lastNotice = null;
                s_lastNoticeUtc = DateTime.MinValue;
                s_noticeSequence = 0;
                s_inventoryExtensions = -1;
                s_vaultExtended = -1;
            }
        }

        private static string StripServerMessagePrefix(string rawMessage)
        {
            if (string.IsNullOrEmpty(rawMessage))
                return string.Empty;

            int idx = 0;
            while (idx < rawMessage.Length && rawMessage[idx] == '0')
                idx++;
            return idx > 0 && idx < rawMessage.Length ? rawMessage[idx..] : rawMessage;
        }

        /// <summary>
        /// Parses a silent <c>[XSHOP_STATE]|points=...|offlevel_sec=...|device_used=...|device_limit=...</c> line.
        /// </summary>
        public static bool TryApplySyncMessage(string rawMessage)
        {
            string normalized = StripServerMessagePrefix(rawMessage);
            if (!normalized.StartsWith("[XSHOP_STATE]|", StringComparison.Ordinal))
                return false;

            lock (s_lock)
            {
                var parts = normalized.Split('|');
                for (int i = 1; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = parts[i][..eq];
                    string v = parts[i][(eq + 1)..];
                    switch (k)
                    {
                        case "points":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pts))
                                s_points = pts;
                            break;
                        case "bound_points":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bpts))
                                s_boundPoints = Math.Max(0, bpts);
                            break;
                        case "offlevel_sec":
                            if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long sec))
                            {
                                s_offLevelBaseSeconds = Math.Max(0, sec);
                                s_offLevelSyncedUtc = DateTime.UtcNow;
                            }
                            break;
                        case "device_used":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int used))
                                s_deviceUsed = Math.Max(0, used);
                            break;
                        case "device_limit":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int lim) && lim > 0)
                                s_deviceLimit = lim;
                            break;
                        case "inv_ext":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int invExt) && invExt >= 0)
                                s_inventoryExtensions = invExt;
                            break;
                        case "vault_ext":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int vaultExt))
                                s_vaultExtended = vaultExt != 0 ? 1 : 0;
                            break;
                    }
                }
                s_hasSynced = true;
            }
            return true;
        }

        public static bool TryConsumeStorageSync(out byte inventoryExtensions, out bool vaultExtended)
        {
            lock (s_lock)
            {
                if (s_inventoryExtensions < 0 && s_vaultExtended < 0)
                {
                    inventoryExtensions = 0;
                    vaultExtended = false;
                    return false;
                }

                inventoryExtensions = (byte)Math.Clamp(s_inventoryExtensions, 0, 4);
                vaultExtended = s_vaultExtended > 0;
                s_inventoryExtensions = -1;
                s_vaultExtended = -1;
                return true;
            }
        }

        /// <summary>
        /// Parses an <c>[XSHOP_MSG]|0|...</c> or <c>[XSHOP_MSG]|1|...</c> feedback line.
        /// </summary>
        public static bool TryParseNoticeMessage(string rawMessage, out bool ok, out string noticeText)
        {
            ok = false;
            noticeText = null;
            string normalized = StripServerMessagePrefix(rawMessage);
            if (!normalized.StartsWith("[XSHOP_MSG]|", StringComparison.Ordinal))
                return false;

            int secondBar = normalized.IndexOf('|', "[XSHOP_MSG]|".Length);
            if (secondBar < 0)
                return false;

            string flag = normalized.Substring("[XSHOP_MSG]|".Length, secondBar - "[XSHOP_MSG]|".Length);
            ok = flag == "1";
            noticeText = normalized[(secondBar + 1)..];

            lock (s_lock)
            {
                s_lastNotice = noticeText;
                s_lastNoticeOk = ok;
                s_lastNoticeUtc = DateTime.UtcNow;
                s_noticeSequence++;
            }
            return true;
        }

        public static string FormatRemainingDuration()
        {
            long sec = RemainingOffLevelSeconds;
            if (sec <= 0)
                return "未开通";

            long days = sec / 86400;
            long hours = (sec % 86400) / 3600;
            long mins = (sec % 3600) / 60;
            if (days > 0)
                return $"剩余 {days}天 {hours}小时";
            if (hours > 0)
                return $"剩余 {hours}小时 {mins}分";
            return $"剩余 {Math.Max(1, mins)}分钟";
        }
    }
}
