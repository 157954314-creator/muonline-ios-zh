using Client.Main.Controls.UI;           // For ChatLogWindow, NotificationManager
using Client.Main.Core.Utilities;       // For PacketHandlerAttribute
using Client.Main.Scenes;               // For GameScene
using Client.Main.Objects.Effects;       // For ChatBubbleObject
using Client.Main.Objects.Player;        // For PlayerObject
using Client.Main.Controls;              // For WalkableWorldControl
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Client.Main.Networking.PacketHandling.Handlers
{
    /// <summary>
    /// Implements IGamePacketHandler to process server and chat messages.
    /// </summary>
    public class ChatMessageHandler : IGamePacketHandler
    {
        // ──────────────────────────── Fields ────────────────────────────
        private readonly ILogger<ChatMessageHandler> _logger;
        private static readonly List<(ServerMessage.MessageType Type, string Message)> _pendingServerMessages = new();
        private static readonly object _pendingServerMessagesLock = new();
        private static readonly Regex _leadingZerosRegex = new Regex(
            @"^0+(?=\S)",  // Remove leading zeros followed by any non-whitespace character
            RegexOptions.Compiled);
        private static readonly object _lastMsgLock = new();
        private static (DateTime Time, string Text) _lastBlueSystemMessage;
        private static readonly object _offlineReportLock = new();
        private static string _pendingOfflineReport;

        // ───────────────────────── Constructors ─────────────────────────
        public ChatMessageHandler(ILoggerFactory loggerFactory)
        {
            _logger = loggerFactory.CreateLogger<ChatMessageHandler>();
        }

        // ─────────────────────── Packet Handlers ────────────────────────

        [PacketHandler(0x0D, PacketRouter.NoSubCode)]  // ServerMessage (0x0D)
        public Task HandleServerMessageAsync(Memory<byte> packet)
        {
            var serverMsg = new ServerMessage(packet);
            string original = serverMsg.Message;
            string stripped = _leadingZerosRegex.Replace(original, "");

            // Intercept mobile X-Shop silent state sync & structured status notices before chat rendering.
            // OpenMU Season 6 ShowMessagePlugIn prepends "000000000" to every ServerMessage, so check stripped text.
            if (Client.Main.Controls.UI.Game.Market.MarketClient.TryApplyTokenMessage(stripped))
            {
                return Task.CompletedTask;
            }

            if (Client.Main.Controls.UI.Game.XShop.XShopState.TryApplySyncMessage(stripped))
            {
                if (Client.Main.Controls.UI.Game.XShop.XShopState.TryConsumeStorageSync(out byte invExt, out bool vaultExt))
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        var charState = MuGame.Network?.GetCharacterState();
                        if (charState != null)
                        {
                            bool expansionChanged = charState.InventoryExpansionState != invExt;
                            charState.InventoryExpansionState = invExt;
                            charState.SetVaultExtended(vaultExt);
                            if (expansionChanged)
                            {
                                charState.RaiseInventoryChanged();
                            }
                        }
                    });
                }
                return Task.CompletedTask;
            }

            if (TryParseOfflineReport(stripped, out string formattedOfflineReport))
            {
                lock (_offlineReportLock)
                {
                    _pendingOfflineReport = formattedOfflineReport;
                }
                return Task.CompletedTask;
            }

            if (Client.Main.Controls.UI.Game.XShop.XShopState.TryParseNoticeMessage(stripped, out _, out string xShopMsg))
            {
                bool isOfflineSummaryLine = xShopMsg.StartsWith("【离线战报】", StringComparison.Ordinal)
                    || xShopMsg.StartsWith("【打怪状态】", StringComparison.Ordinal);
                MuGame.ScheduleOnMainThread(() =>
                {
                    if (MuGame.Instance?.ActiveScene is GameScene gs)
                    {
                        if (!isOfflineSummaryLine)
                        {
                            gs.ShowNotificationMessage(ServerMessage.MessageType.GoldenCenter, xShopMsg);
                        }
                        gs.ChatLog?.AddMessage("System", xShopMsg, Client.Main.Models.MessageType.System);
                    }
                    else
                    {
                        lock (_pendingServerMessagesLock)
                        {
                            _pendingServerMessages.Add((ServerMessage.MessageType.BlueNormal, xShopMsg));
                        }
                    }
                });
                return Task.CompletedTask;
            }

            string cleaned = Localization.ServerMessageTranslator.Translate(stripped);
            cleaned = Localization.Loc.TranslateServerMessage(cleaned);

            var scene = MuGame.Instance?.ActiveScene as GameScene;
            if (scene == null)
            {
                _logger.LogWarning(
                    "GameScene is null when handling ServerMessage (0x0D). Queuing message: Type={Type}, Content='{Message}'",
                    serverMsg.Type, cleaned);

                lock (_pendingServerMessagesLock)
                {
                    _pendingServerMessages.Add((serverMsg.Type, cleaned));
                }
                return Task.CompletedTask;
            }

            try
            {
                _logger.LogInformation(
                    "Received ServerMessage (0x0D): Type={Type}, Original='{Original}', Cleaned='{Cleaned}'",
                    serverMsg.Type, original, cleaned);

                // for contextual popups (e.g., buy failed reason), remember last BlueNormal
                if (serverMsg.Type == ServerMessage.MessageType.BlueNormal && !string.IsNullOrWhiteSpace(cleaned))
                {
                    lock (_lastMsgLock)
                    {
                        _lastBlueSystemMessage = (DateTime.UtcNow, cleaned);
                    }

                    // Only show as an NPC overhead speech bubble if we JUST interacted with an actual NPC on this map
                    // within the last 3 seconds (prevents system messages like level-up from attaching to recycled monster IDs).
                    var characterState = MuGame.Network?.GetCharacterState();
                    if (characterState != null &&
                        characterState.LastNpcNetworkId != 0 &&
                        characterState.LastNpcMapId == characterState.MapId &&
                        (DateTime.UtcNow - characterState.LastNpcTalkedAtUtc).TotalSeconds <= 3.0)
                    {
                        ushort npcId = characterState.LastNpcNetworkId;
                        ushort npcType = characterState.LastNpcTypeNumber;
                        characterState.LastNpcTalkedAtUtc = DateTime.MinValue;

                        // Try to show chat bubble above the NPC (strictly verify target is an NPCObject, never a monster/player)
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            if (scene?.World == null) return;

                            var world = scene.World;
                            if (world.TryGetWalkerById(npcId, out var walker) && walker is Client.Main.Objects.NPCObject)
                            {
                                string npcName = NpcDatabase.GetNpcName(npcType);
                                var bubble = new ChatBubbleObject(cleaned, npcId, npcName);
                                world.Objects.Add(bubble);

                                _logger.LogDebug("Created chat bubble for NPC {NpcId} ({NpcName}): '{Message}'", npcId, npcName, cleaned);
                            }
                        });
                    }
                }

                // Translate OpenMU global event & system notices to Chinese when Chinese UI is active
                cleaned = Localization.Loc.TranslateServerMessage(cleaned);

                // Queue for UI-thread processing in GameScene
                if (serverMsg.Type != ServerMessage.MessageType.BlueNormal)
                {
                    scene.ShowNotificationMessage(serverMsg.Type, cleaned);
                }

                // Also print to console with prefix based on message type
                string prefix = serverMsg.Type switch
                {
                    ServerMessage.MessageType.GoldenCenter => "[GOLDEN]: ",
                    ServerMessage.MessageType.BlueNormal => "[SYSTEM]: ",
                    ServerMessage.MessageType.GuildNotice => "[GUILD_NOTICE]: ",
                    _ => "[SERVER]: "
                };
                Console.WriteLine($"{prefix}{cleaned}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing ServerMessage (0x0D).");
            }

            return Task.CompletedTask;
        }

        [PacketHandler(0x01, PacketRouter.NoSubCode)]  // ObjectMessage (0x01)
        public Task HandleObjectMessageAsync(Memory<byte> packet)
        {
            try
            {
                var msg = new ObjectMessage(packet);
                ushort targetId = (ushort)(msg.ObjectId & 0x7FFF);
                string text = msg.Message ?? string.Empty;

                _logger.LogInformation("Received ObjectMessage (0x01): Target={TargetId:X4}, Text='{Text}'", targetId, text);

                MuGame.ScheduleOnMainThread(() =>
                {
                    var scene = MuGame.Instance?.ActiveScene as GameScene;
                    if (scene?.World == null)
                    {
                        return;
                    }

                    var world = scene.World;
                    if (world.TryGetWalkerById(targetId, out var target) && target != null)
                    {
                        // Reuse chat bubble UI to show NPC/player overhead messages.
                        var bubble = new ChatBubbleObject(text, targetId, target.DisplayName);
                        world.Objects.Add(bubble);
                    }

                    scene.ChatLog?.AddMessage("System", text, Client.Main.Models.MessageType.System);
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error parsing ObjectMessage (0x01).");
            }

            return Task.CompletedTask;
        }

        [PacketHandler(0x00, PacketRouter.NoSubCode)]  // ChatMessage (0x00)
        public Task HandleChatMessageAsync(Memory<byte> packet)
        {
            var scene = MuGame.Instance?.ActiveScene as GameScene;
            if (scene == null)
            {
                _logger.LogWarning(
                    "GameScene is null when handling ChatMessage (0x00). Cannot display message.");
                return Task.CompletedTask;
            }

            try
            {
                var chatMsg = new ChatMessage(packet);
                _logger.LogInformation(
                    "Received ChatMessage (0x00): From={Sender}, Type={Type}, Message='{Message}'",
                    chatMsg.Sender, chatMsg.Type, chatMsg.Message);

                string sender = chatMsg.Sender;
                string rawText = chatMsg.Message;
                var type = chatMsg.Type;

                var dispatch = new ChatDispatch(scene, sender, rawText, type);
                MuGame.ScheduleOnMainThread(ProcessChatOnMainThread, dispatch);

                string prefix = type switch
                {
                    ChatMessage.ChatMessageType.Whisper => $"Whisper [{sender}]: ",
                    ChatMessage.ChatMessageType.Normal => $"[{sender}]: ",
                    _ => $"[{sender} ({type})]: "
                };
                Console.WriteLine($"{prefix}{rawText}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error parsing ChatMessage (0x00).");
            }

            return Task.CompletedTask;
        }

        private void ProcessChatOnMainThread(ChatDispatch dispatch)
        {
            var scene = dispatch.Scene;
            if (scene == null)
            {
                _logger.LogWarning("ChatLogWindow not found for ChatMessage from {Sender}.", dispatch.Sender);
                return;
            }

            var chatLog = scene.ChatLog;
            if (chatLog == null)
            {
                _logger.LogWarning("ChatLogWindow not found for ChatMessage from {Sender}.", dispatch.Sender);
                return;
            }

            var type = dispatch.Type;
            var rawText = dispatch.RawText;

            Models.MessageType uiType;
            string display = rawText;

            if (type == ChatMessage.ChatMessageType.Whisper)
            {
                uiType = Models.MessageType.Whisper;
                // Play whisper sound when receiving a whisper message
                Controllers.SoundController.Instance.PlayBuffer("Sound/iWhisper.wav");
            }
            else if (rawText.StartsWith("~"))
            {
                uiType = Models.MessageType.Party;
                display = rawText[1..].TrimStart();
            }
            else if (rawText.StartsWith("@"))
            {
                uiType = Models.MessageType.Guild;
                display = rawText[1..].TrimStart();
            }
            else if (rawText.StartsWith("$"))
            {
                uiType = Models.MessageType.Gens;
                display = rawText[1..].TrimStart();
            }
            else
            {
                uiType = Models.MessageType.Chat;
            }

            chatLog.AddMessage(dispatch.Sender, display, uiType);

            if (scene.World is WalkableWorldControl world)
            {
                PlayerObject player = null;
                var players = world.Players;
                for (int i = 0; i < players.Count; i++)
                {
                    var candidate = players[i];
                    if (candidate != null &&
                        string.Equals(candidate.Name, dispatch.Sender, StringComparison.OrdinalIgnoreCase))
                    {
                        player = candidate;
                        break;
                    }
                }

                if (player == null && world is WalkableWorldControl walk &&
                    walk.Walker is PlayerObject hero &&
                    string.Equals(hero.Name, dispatch.Sender, StringComparison.OrdinalIgnoreCase))
                {
                    player = hero;
                }

                if (player != null)
                {
                    ChatBubbleObject existingBubble = null;
                    var objects = world.Objects.GetSnapshot();
                    for (int i = 0; i < objects.Count; i++)
                    {
                        if (objects[i] is ChatBubbleObject bubble &&
                            bubble.TargetId == player.NetworkId)
                        {
                            existingBubble = bubble;
                            break;
                        }
                    }
                    
                    if (existingBubble != null)
                    {
                        existingBubble.AppendMessage(display);
                    }
                    else
                    {
                        var bubble = new ChatBubbleObject(display, player.NetworkId, dispatch.Sender);
                        world.Objects.Add(bubble);
                    }
                }
            }
        }

        // ───────────────────────── Static API ──────────────────────────

        /// <summary>
        /// Consumes any queued offline leveling report modal text once GameScene is visible.
        /// </summary>
        public static bool TryTakePendingOfflineReport(out string reportText)
        {
            lock (_offlineReportLock)
            {
                if (string.IsNullOrEmpty(_pendingOfflineReport))
                {
                    reportText = null;
                    return false;
                }

                reportText = _pendingOfflineReport;
                _pendingOfflineReport = null;
                return true;
            }
        }

        private static bool TryParseOfflineReport(string raw, out string formatted)
        {
            formatted = null;
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith("[OFFLINE_REPORT]|", StringComparison.Ordinal))
                return false;

            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            var parts = raw.Split('|');
            for (int i = 1; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq > 0)
                {
                    fields[parts[i].Substring(0, eq)] = parts[i].Substring(eq + 1);
                }
            }

            string GetStr(string key, string fallback = "") =>
                fields.TryGetValue(key, out var val) && !string.IsNullOrEmpty(val) ? val : fallback;
            long GetLong(string key) =>
                fields.TryGetValue(key, out var val) && long.TryParse(val, out var n) ? n : 0;

            string charName = GetStr("c", "当前角色");
            long durSec = Math.Max(0, GetLong("d"));
            long activeSec = Math.Max(0, GetLong("a"));
            long kills = Math.Max(0, GetLong("k"));
            long attacks = Math.Max(0, GetLong("atk"));
            long totalExp = Math.Max(0, GetLong("exp"));
            long startLvl = GetLong("sl");
            long endLvl = GetLong("el");
            long startMaster = GetLong("sml");
            long endMaster = GetLong("eml");
            long zenDelta = GetLong("zen");
            long loot = Math.Max(0, GetLong("loot"));
            long idleBeforeEnd = Math.Max(0, GetLong("idle"));
            long endedAgo = Math.Max(0, GetLong("ago"));
            string stopReason = GetStr("st", "已结束");

            int activePct = (attacks <= 0 && kills <= 0)
                ? 0
                : (durSec < 10 ? 100 : (int)Math.Clamp(Math.Round(activeSec * 100.0 / durSec), 0, 100));

            string combatVerdict;
            if (attacks <= 0 && kills <= 0)
            {
                combatVerdict = "未检测到打怪（请检查挂机技能/范围或怪点）";
            }
            else if (activePct >= 85 && idleBeforeEnd < 90)
            {
                combatVerdict = $"一直在持续打怪（有效打怪 {FormatDurationCn(activeSec)} / {activePct}%）";
            }
            else if (activePct >= 50)
            {
                combatVerdict = $"持续打怪中（有效打怪 {FormatDurationCn(activeSec)} / {activePct}%）";
            }
            else
            {
                combatVerdict = $"仅部分时间打怪（有效打怪 {FormatDurationCn(activeSec)} / {activePct}%）";
            }

            string levelText;
            if (endLvl > startLvl)
                levelText = $"Lv.{startLvl} → {endLvl}（+{endLvl - startLvl}级）";
            else if (endMaster > startMaster)
                levelText = $"大师Lv.{startMaster} → {endMaster}（+{endMaster - startMaster}级）";
            else
                levelText = endMaster > 0 ? $"大师Lv.{endMaster}" : $"Lv.{endLvl}";

            string expLine = $"获取经验：+{totalExp:N0}（{levelText}）";
            if (durSec >= 60 && totalExp > 0)
            {
                double expPerHour = totalExp * 3600.0 / durSec;
                expLine += $"\n平均效率：{FormatCompactExp(expPerHour)} / 小时";
            }

            string zenText = zenDelta >= 0 ? $"+{zenDelta:N0}" : $"{zenDelta:N0}";
            string stopLine = endedAgo >= 60
                ? $"结束状态：{stopReason}（约 {FormatDurationCn(endedAgo)} 前结束）"
                : $"结束状态：{stopReason}";

            var lines = new List<string>
            {
                "【离线挂机战报】",
                $"角色：{charName}   挂机总时长：{FormatDurationCn(durSec)}",
                expLine,
                $"打怪状态：{combatVerdict}",
                $"打怪统计：击杀 {kills:N0} 只   出招 {attacks:N0} 次",
            };

            if ((attacks > 0 || kills > 0) && idleBeforeEnd >= 120)
            {
                lines.Add($"停手提示：结束前约 {FormatDurationCn(idleBeforeEnd)} 未检测到打怪");
            }

            lines.Add($"金币 / 拾取：{zenText} 金币   拾取 {loot} 件");
            lines.Add(stopLine);

            formatted = string.Join("\n", lines);
            return true;
        }

        private static string FormatDurationCn(long seconds)
        {
            if (seconds <= 0) return "0秒";
            if (seconds < 60) return $"{seconds}秒";
            if (seconds < 3600) return $"{seconds / 60}分{seconds % 60}秒";
            long hours = seconds / 3600;
            long mins = (seconds % 3600) / 60;
            return mins > 0 ? $"{hours}小时{mins}分" : $"{hours}小时";
        }

        private static string FormatCompactExp(double expPerHour)
        {
            if (expPerHour >= 100_000_000)
                return $"{expPerHour / 100_000_000.0:F2}亿";
            if (expPerHour >= 10_000)
                return $"{expPerHour / 10_000.0:F1}万";
            return $"{expPerHour:N0}";
        }

        /// <summary>
        /// Retrieves and clears any queued server messages for processing when the scene is ready.
        /// </summary>
        public static List<(ServerMessage.MessageType Type, string Message)> TakePendingServerMessages()
        {
            lock (_pendingServerMessagesLock)
            {
                var copy = new List<(ServerMessage.MessageType, string)>(_pendingServerMessages);
                _pendingServerMessages.Clear();
                return copy;
            }
        }

        /// <summary>
        /// Returns last BlueNormal message if it's not older than maxAgeMs. Otherwise null.
        /// </summary>
        public static string TryGetRecentBlueSystemMessage(int maxAgeMs = 1500)
        {
            lock (_lastMsgLock)
            {
                if (string.IsNullOrEmpty(_lastBlueSystemMessage.Text)) return null;
                if ((DateTime.UtcNow - _lastBlueSystemMessage.Time).TotalMilliseconds <= maxAgeMs)
                {
                    return _lastBlueSystemMessage.Text;
                }
                return null;
            }
        }

        public static string TryConsumeBlueSystemMessageSince(DateTime sinceUtc)
        {
            lock (_lastMsgLock)
            {
                if (string.IsNullOrEmpty(_lastBlueSystemMessage.Text))
                    return null;
                if (_lastBlueSystemMessage.Time >= sinceUtc)
                {
                    string text = Localization.Loc.TranslateServerMessage(_lastBlueSystemMessage.Text);
                    _lastBlueSystemMessage = default;
                    return text;
                }
                return null;
            }
        }

        private sealed class ChatDispatch
        {
            public GameScene Scene { get; }
            public string Sender { get; }
            public string RawText { get; }
            public ChatMessage.ChatMessageType Type { get; }

            public ChatDispatch(GameScene scene, string sender, string rawText, ChatMessage.ChatMessageType type)
            {
                Scene = scene;
                Sender = sender;
                RawText = rawText;
                Type = type;
            }
        }
    }
}
