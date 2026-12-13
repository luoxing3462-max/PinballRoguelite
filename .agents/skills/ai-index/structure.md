# Structure Rules

- GameRoot owns scene bootstrap and transitions among home, gameplay, and result flows.
- RunState and BattleProgression own sequential battle progression.
- GameplayScreen coordinates one combat level, while PinballBoard creates physical board objects and tracks active marbles.
- Marble, Bumper2D, and ScoringZone own local Rigidbody2D and Collider2D behavior. ScoreManager owns per-launch scoring and settlement.
- UI.prefab owns the runtime UI root, Canvas configuration, raycaster, and EventSystem. GameRoot instantiates it before adding a screen.
- UiFactory and SpriteFactory are shared construction owners; screen-specific behavior stays with its screen.
- Add runtime code to the existing owning module. Keep Editor tooling in Assets/Editor and maintained tests in Assets/Tests.