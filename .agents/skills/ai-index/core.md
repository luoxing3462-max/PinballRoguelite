# Core Module

GameRoot loads permanent data and shows the home screen at startup. StartRun initializes RunState and mounts its first GameplayScreen. The level order and default territory come from Assets/Resources/Gameplay/V4BattleProgression.json.

RunState owns the active battle level and carries ammo, the opening core, cards, run effects and triggers between battles. GameplayScreen waits for the board and pending effects to resolve before it reports victory. Normal victories advance RunState through GameRoot. The final Boss result saves territory completion and returns to the home screen on player confirmation.

V4CardCollection stores territory completion with permanent gold, card unlocks and talents.
