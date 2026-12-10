# Project: Rogue Trader Skyrim-Style Follower AI Mod

## Hard Technical Rules
1. Target `.NET Framework 4.8.1`, C#, Harmony 2 (`0Harmony.dll`), and built-in Unity Mod Manager (UMM).
2. NEVER guess Owlcat/Kingmaker class names, namespaces, properties, or method signatures. Always search `./refs/decompiled/` first and cite the exact file/signature you found.
3. All Harmony patches and per-tick AI loops MUST be wrapped in `try/catch` blocks that log full stack traces via UMM logger (`GameLogFull.txt`) and cleanly yield/end the turn on error so combat can NEVER softlock.
4. Never hardcode companion names or ability GUIDs for core logic. Identify companions dynamically via party/player-faction checks (`!unit.IsMainCharacter`) so base companions, mercenaries, secret companions, DLC companions (Kibellah, Solomorne + Glaito/Overseer familiars, Eogunn Februs, Stella), and summons all work automatically.
5. Keep architecture modular:
   - `Core/`: Turn interception, softlock watchdog, UMM settings UI
   - `Exploration/`: Main-character selection lock, out-of-combat auto-heal
   - `Brain/`: Utility scorer, action sequencer, pathfinding/cover evaluator
   - `Items/`: Quick-slot/belt consumable scanner (Medkits, Stimms, Grenades)
   - `Handlers/`: Lightweight mechanic adapters (Bladedancer HP floor, Overseer familiars, Motive Force, Psychic Trail/Flare, 2x2 unit sizing)