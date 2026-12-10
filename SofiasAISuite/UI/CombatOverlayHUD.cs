using System;
using System.Collections.Generic;
using SofiasAISuite.Brain;
using SofiasAISuite.Concurrency;
using SofiasAISuite.Core;
using SofiasAISuite.SpaceCombat;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UI.Models;
using UnityEngine;

namespace SofiasAISuite.UI
{
    public sealed class CombatOverlayHUD : MonoBehaviour
    {
        private const int WindowId = 409712;
        private const float WindowWidth = 460f;
        private const float CollapsedHeight = 88f;

        private static GameObject? _hostObject;
        private static CombatOverlayHUD? _instance;

        private Rect _windowRect = new Rect(20f, 80f, WindowWidth, CollapsedHeight);
        private bool _partyDrawerExpanded;
        private bool _positionInitialized;

        public static void Attach()
        {
            try
            {
                if (_hostObject != null)
                {
                    return;
                }

                _hostObject = new GameObject("SofiasAISuite_CombatOverlayHUD");
                DontDestroyOnLoad(_hostObject);
                _instance = _hostObject.AddComponent<CombatOverlayHUD>();
            }
            catch (Exception ex)
            {
                Main.Error("CombatOverlayHUD.Attach()", ex);
            }
        }

        public static void Detach()
        {
            try
            {
                if (_hostObject != null)
                {
                    Destroy(_hostObject);
                    _hostObject = null;
                    _instance = null;
                }
            }
            catch (Exception ex)
            {
                Main.Error("CombatOverlayHUD.Detach()", ex);
            }
        }

        private void OnGUI()
        {
            try
            {
                if (!ShouldDisplay())
                {
                    return;
                }

                if (!_positionInitialized && Main.Settings != null)
                {
                    _windowRect.x = Mathf.Clamp(Main.Settings.HudPosX, 0f, Math.Max(0f, Screen.width - WindowWidth));
                    _windowRect.y = Mathf.Clamp(Main.Settings.HudPosY, 0f, Math.Max(0f, Screen.height - CollapsedHeight));
                    if (Main.SuiteSettings?.HudAndPacing?.RememberHudCollapseState == true)
                    {
                        _partyDrawerExpanded = Main.SuiteSettings.HudAndPacing.HudPartyDrawerExpanded;
                    }
                    _positionInitialized = true;
                }

                List<BaseUnitEntity>? party = Game.Instance?.Player?.PartyAndPets;
                int rowCount = (_partyDrawerExpanded && party != null) ? party.Count : 0;
                _windowRect.width = WindowWidth;
                _windowRect.height = CollapsedHeight + (_partyDrawerExpanded ? (26f + rowCount * 24f) : 0f);

                Rect updated = GUI.Window(WindowId, _windowRect, DrawWindow, "Follower AI Tactical HUD (F10)");
                if (Math.Abs(updated.x - _windowRect.x) > 0.5f || Math.Abs(updated.y - _windowRect.y) > 0.5f)
                {
                    _windowRect = updated;
                    if (Main.Settings != null)
                    {
                        Main.Settings.HudPosX = updated.x;
                        Main.Settings.HudPosY = updated.y;
                    }
                }
            }
            catch (Exception ex)
            {
                Main.Error("CombatOverlayHUD.OnGUI()", ex);
            }
        }

        private static bool ShouldDisplay()
        {
            if (!Main.IsEnabled || Main.Settings == null || !Main.Settings.ShowCombatOverlayHUD)
            {
                return false;
            }

            Game? game = Game.Instance;
            if (game?.TurnController == null || game.RootUiContext == null)
            {
                return false;
            }

            // Visible during ground tactical combat OR Space Combat; hide in cutscenes, loading, fullscreen UI
            if (!game.TurnController.TurnBasedModeActive)
            {
                return false;
            }

            if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.SpaceCombat)
            {
                return false;
            }

            if (game.RootUiContext.FullScreenUIType != FullScreenUIType.Unknown)
            {
                return false;
            }

            return true;
        }

        private void DrawWindow(int id)
        {
            GUI.DragWindow(new Rect(0f, 0f, WindowWidth, 22f));

            if (Game.Instance?.TurnController?.IsSpaceCombat == true)
            {
                DrawSpaceCombatBar();
                return;
            }

            GUILayout.BeginVertical();

            // Row 1: Quick Mode Buttons
            GUILayout.BeginHorizontal();

            bool isSolo = Main.Settings.ActiveControlMode == ControlMode.SoloProtagonist && !ControlModeState.IsPaused;
            bool isAuto = Main.Settings.ActiveControlMode == ControlMode.FullAutoBattler && !ControlModeState.IsPaused;
            bool isPaused = ControlModeState.IsPaused;

            Color prevBg = GUI.backgroundColor;

            GUI.backgroundColor = isSolo ? Color.green : prevBg;
            if (GUILayout.Button("Solo Mode", GUILayout.Height(22f)))
            {
                ControlModeState.IsPaused = false;
                Main.Settings.ActiveControlMode = ControlMode.SoloProtagonist;
                TurnOrchestrator.Reset("Switched to Solo Mode via HUD");
            }

            GUI.backgroundColor = isAuto ? Color.cyan : prevBg;
            if (GUILayout.Button("Auto-Battler", GUILayout.Height(22f)))
            {
                ControlModeState.IsPaused = false;
                Main.Settings.ActiveControlMode = ControlMode.FullAutoBattler;
                TurnOrchestrator.Reset("Switched to Auto-Battler via HUD");
            }

            GUI.backgroundColor = isPaused ? Color.yellow : prevBg;
            if (GUILayout.Button(isPaused ? "PAUSED (F8)" : "Pause AI (F8)", GUILayout.Height(22f)))
            {
                Hotkeys.TogglePause();
            }

            GUI.backgroundColor = prevBg;
            string waveBadge = Main.Settings.ActiveWaveMode switch
            {
                WaveMode.ModeA_Opportunistic => "Wave A",
                WaveMode.ModeB_SideBasedAllParty => "Wave B",
                WaveMode.ModeB_LordCaptainThenSquad => "LC->Wave",
                _ => "Seq"
            };
            if (GUILayout.Button(waveBadge, GUILayout.Width(66f), GUILayout.Height(22f)))
            {
                int next = ((int)Main.Settings.ActiveWaveMode + 1) % Enum.GetValues(typeof(WaveMode)).Length;
                Main.Settings.ActiveWaveMode = (WaveMode)next;
                WaveOrchestrator.Reset($"WaveMode cycled to {Main.Settings.ActiveWaveMode} via HUD");
            }

            if (GUILayout.Button(_partyDrawerExpanded ? "− Party" : "+ Party", GUILayout.Width(64f), GUILayout.Height(22f)))
            {
                _partyDrawerExpanded = !_partyDrawerExpanded;
                if (Main.SuiteSettings?.HudAndPacing?.RememberHudCollapseState == true)
                {
                    Main.SuiteSettings.HudAndPacing.HudPartyDrawerExpanded = _partyDrawerExpanded;
                }
            }

            GUILayout.EndHorizontal();

            // Row 2: Live AI Thought Ticker (shows multi-unit wave line when a concurrent wave is active)
            string ticker = isPaused
                ? "PAUSED — Manual player control active"
                : (WaveOrchestrator.IsWaveActive && !string.IsNullOrEmpty(WaveOrchestrator.LiveWaveTicker)
                    ? WaveOrchestrator.LiveWaveTicker
                    : TurnOrchestrator.LastDecisionSummary);
            GUILayout.Label($"<b>Live:</b> {ticker}");

            // Expandable Party Drawer
            if (_partyDrawerExpanded)
            {
                DrawPartyDrawer();
            }

            GUILayout.EndVertical();
        }

        private void DrawSpaceCombatBar()
        {
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();

            Color prevBg = GUI.backgroundColor;

            GUI.backgroundColor = Main.Settings.EnableSpaceCombatAI && !ControlModeState.IsPaused ? Color.cyan : prevBg;
            if (GUILayout.Button(Main.Settings.EnableSpaceCombatAI ? "Auto-Captain: ON" : "Auto-Captain: OFF", GUILayout.Height(22f)))
            {
                Main.Settings.EnableSpaceCombatAI = !Main.Settings.EnableSpaceCombatAI;
                SpaceCombatOrchestrator.Reset("Toggled Auto-Captain via HUD");
            }

            GUI.backgroundColor = prevBg;
            if (GUILayout.Button($"Stance: {Main.Settings.SpaceStance}", GUILayout.Height(22f)))
            {
                int next = ((int)Main.Settings.SpaceStance + 1) % Enum.GetValues(typeof(SpaceTacticalStance)).Length;
                Main.Settings.SpaceStance = (SpaceTacticalStance)next;
            }

            GUI.backgroundColor = ControlModeState.IsPaused ? Color.yellow : prevBg;
            if (GUILayout.Button(ControlModeState.IsPaused ? "PAUSED (F8)" : "Pause AI (F8)", GUILayout.Height(22f)))
            {
                Hotkeys.TogglePause();
            }

            GUI.backgroundColor = prevBg;
            GUILayout.EndHorizontal();

            string ticker = ControlModeState.IsPaused
                ? "PAUSED — Manual bridge control active"
                : SpaceCombatOrchestrator.LastBridgeThought;
            GUILayout.Label($"<b>Bridge:</b> {ticker}");

            GUILayout.EndVertical();
        }

        private static void DrawPartyDrawer()
        {
            List<BaseUnitEntity>? party = Game.Instance?.Player?.PartyAndPets;
            if (party == null || party.Count == 0)
            {
                return;
            }

            GUILayout.Space(4f);
            for (int i = 0; i < party.Count; i++)
            {
                BaseUnitEntity unit = party[i];
                if (unit == null || unit is StarshipEntity)
                {
                    continue;
                }

                string key = ControlModeState.GetUnitKey(unit);
                bool defaultAi = !unit.IsMainCharacter;
                bool aiOn = Main.Settings.GetUnitOverride(key, defaultAi);

                GUILayout.BeginHorizontal();

                string displayName = unit.IsMainCharacter ? $"{unit.CharacterName} (LC)" : unit.CharacterName;
                bool newAiOn = GUILayout.Toggle(aiOn, $" {displayName}", GUILayout.Width(175f));
                if (newAiOn != aiOn)
                {
                    Main.Settings.ActiveControlMode = ControlMode.CustomPerUnit;
                    Main.Settings.SetUnitOverride(key, unit.CharacterName, newAiOn);
                }

                CombatRole role = Main.Settings.GetUnitRoleOverride(key);
                string roleText = role == CombatRole.Auto ? $"Auto ({RoleDetector.DetectRole(unit)})" : role.ToString();
                if (GUILayout.Button(roleText, GUILayout.Width(160f), GUILayout.Height(20f)))
                {
                    int next = ((int)role + 1) % Enum.GetValues(typeof(CombatRole)).Length;
                    Main.Settings.SetUnitRoleOverride(key, unit.CharacterName, (CombatRole)next);
                }

                bool beltOn = Main.Settings.GetUnitBeltAllowed(key);
                if (GUILayout.Button(beltOn ? "Belt: ON" : "Belt: OFF", GUILayout.Width(76f), GUILayout.Height(20f)))
                {
                    Main.Settings.SetUnitBeltAllowed(key, unit.CharacterName, !beltOn);
                }

                GUILayout.EndHorizontal();
            }
        }
    }
}
