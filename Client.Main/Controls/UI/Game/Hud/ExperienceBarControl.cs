#nullable enable
using Client.Main.Core.Client;
using Client.Main.Models;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Experience bar control - displays current level progress as percentage.
    /// Positioned near the skill quick slot at the bottom of the screen.
    /// </summary>
    public class ExperienceBarControl : UIControl
    {
        private readonly CharacterState _characterState;
        private readonly LabelControl _expLabel;

        public ExperienceBarControl(CharacterState characterState)
        {
            _characterState = characterState;

            // Position at bottom-center, below skill slot
            Align = ControlAlign.HorizontalCenter | ControlAlign.Bottom;
            Margin = new Margin { Bottom = 5 }; // Just above bottom edge, below skill slot

            ViewSize = new Point(120, 20);
            Interactive = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;

            // Experience percentage label
            _expLabel = new LabelControl
            {
                Text = "EXP: 0.0%",
                TextColor = Color.Cyan,
                X = 0,
                Y = 0,
                ViewSize = new Point(120, 20),
                Scale = 0.75f,
                TextAlign = HorizontalAlign.Center
            };
            Controls.Add(_expLabel);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            UpdateExpLabel();
        }

        private void UpdateExpLabel()
        {
            // Calculate experience requirement for current level (Season 6 formula incl. level >= 256)
            ushort currentLevel = _characterState.Level;
            ulong prevLevelExp = CharacterState.CalculateExperienceForLevel(currentLevel);
            ulong nextLevelExp = _characterState.ExperienceForNextLevel > prevLevelExp
                ? _characterState.ExperienceForNextLevel
                : CharacterState.CalculateExperienceForLevel(currentLevel + 1);

            // Calculate experience range for current level
            ulong expInCurrentLevel = _characterState.Experience >= prevLevelExp ? _characterState.Experience - prevLevelExp : 0UL;
            ulong expNeededForLevel = nextLevelExp > prevLevelExp ? nextLevelExp - prevLevelExp : 0UL;

            // Calculate percentage (0-100%)
            double expPercent = expNeededForLevel > 0 ? Math.Clamp((expInCurrentLevel / (double)expNeededForLevel) * 100.0, 0.0, 100.0) : 0.0;

            _expLabel.Text = $"EXP: {expPercent:F1}%";
        }
    }
}
