# Multiplayer flow checklist

Run this checklist in the Unity Editor or a development build after importing the changed assets.

- [ ] Open `Home` and confirm `FusionNetworkRoot` has one `NetworkRunner`, one `NetworkSceneManagerDefault`, and one `FusionLauncher`.
- [ ] Create a room as Host. Confirm the lobby view appears once and the Host occupies slot 1.
- [ ] Join the same six-digit room from a second client. Confirm the second client occupies one slot and no duplicate slot/listener appears.
- [ ] Toggle `READY` on the client. Confirm the Host sees the replicated state and the Start button enables only when every player is ready.
- [ ] Start from the Host. Confirm the sequence is `Home -> Loading -> Multiplayer` with no fixed-delay retry.
- [ ] Confirm one player `NetworkObject` is spawned per occupied lobby slot and each `PlayerRef` is mapped through `SetPlayerObject`.
- [ ] Hold movement and cast the configured skill. Confirm mana, cooldown, authoritative hitbox, damage, death, and VFX stop/reset paths.
- [ ] Leave from the client and confirm the Host removes that lobby slot without affecting other players.
- [ ] Close the Host and confirm the client returns to Home with a clear "Host left" message.
- [ ] Temporarily remove the LobbyManager prefab, scene manager, player prefab, or GamePlayerSpawner reference and confirm validation/fail-fast errors identify the missing dependency.
- [ ] Run the EditMode tests under `SurvivorJourney.Tests`: stat cache/invalidation, resource clamping, and deterministic combat formulas.
