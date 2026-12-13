# PinballRoguelite Project Guidance

## Purpose

- Unity 6 portrait 2D pinball Roguelite demo with a home screen, linear pinball battles, and a final Boss settlement.
- Preserve the established gameplay rules and use temporary geometric art unless the user requests a redesign.
- The external Godot project is reference-only; never modify or delete it from this project.

## Structure

- Assets/Scripts/Core: run state, linear battle configuration, palette, and the GameRoot screen flow.
- Assets/Scripts/Gameplay: board construction, marble physics, scoring, level configuration, and gameplay flow.
- Assets/Scripts/UI and Assets/Scripts/Shared: reusable runtime UI and visual helpers.
- Assets/Resources/Prefabs/UI.prefab: runtime UI root, Canvas configuration, and EventSystem.
- Assets/Editor and Assets/Tests: validation/build tooling and EditMode/PlayMode tests. `WebGlBuild` is the explicit local WebGL/GitHub Pages export entry point.
- Tools/External: retained third-party source references; it is not a Unity runtime asset root.

## Boundaries

- Target Unity 6000.3.27f2; keep the project portrait-first and Windows Editor compatible.
- Use Rigidbody2D and Collider2D for the launch path and playfield physics; do not replace travel with teleportation.
- Preserve the fixed lower-right launcher, independent rising lane, top turn, and center-playfield entry.
- Generate a fresh central bumper layout for every gameplay-screen creation while preserving peg clearance and protected launcher/bin regions.
- Preserve eight bottom settlement slots: two ×1, one ×0, and five random ×2～×5 slots, with their positions shuffled per board.
- Keep generated Unity folders and task Cache out of maintained source.
- This directory currently has no Git repository metadata; do not claim commit or push delivery.

## Qin Unity Skills

- `qin-unity-skills` is a user-global Codex plugin. Project rules, the project AI index, and explicit user instructions take precedence over its guidance.
- Select `unity-ui-skill` for UI Toolkit, Canvas, responsive layout, artwork intake, localization, and interaction work.
- Select `unity-animation-skill` for Animator, Animation Clip, 2D rig, Sprite Skin, skeletal-animation, and Spine work.
- Select `unity-assets-skill` for Prefab or scene placement, asset moves, reference-safe migration, and texture intake.
- Select `unity-code-skill` for Unity C# design, runtime ownership, performance, allocation, and garbage-collection work.
- Select `unity-effects-skill` for particles, VFX, Shader Graph, HLSL, materials, and effect lifetime work.
- Select `unity-testing-skill` after important functional changes to choose and run the smallest relevant Unity validation.
- Read the selected Skill's `SKILL.md` before acting. Skills are selected per task and do not replace this project's explicit physics, UI, asset, and verification constraints.

## Navigation and Definition of Done

- Start with .agents/skills/ai-index/SKILL.md and select only the relevant module route.
- Follow .agents/skills/ai-index/verification.md for the smallest convincing Unity check.
- A change is done when source references are valid, relevant Unity checks pass, and disposable task artifacts are cleaned.

