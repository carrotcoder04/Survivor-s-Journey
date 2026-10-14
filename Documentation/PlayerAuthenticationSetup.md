# Player authentication and room tickets

Room APIs now require the `X-PlayFab-SessionTicket` header. The backend verifies
that ticket with PlayFab Server `AuthenticateSessionTicket`, then uses the returned
PlayFab ID as the authoritative `UserId`. A Unity client never submits `UserId` to
the backend.

## Backend configuration

Set these values as process environment variables or through the deployment secret
manager. Do not add them to a Unity prefab, scene, script, or tracked JSON file.

```text
PlayFab__TitleId=<your PlayFab title ID>
PLAYFAB_SECRET_KEY=<server secret key for that title>
ROOM_JOIN_TICKET_SECRET=<base64 random 32-byte-or-longer secret>
```

`ROOM_JOIN_TICKET_SECRET` signs admission tickets for a dedicated server. It is
passed only to the allocated dedicated-server process. To rotate it, set a new
active key ID in `RoomJoinTicket:ActiveKeyId`, set the old ID in
`RoomJoinTicket:PreviousKeyId`, and supply the old secret in
`ROOM_JOIN_TICKET_PREVIOUS_SECRET`. New tickets use the active key; allocated
servers accept both keys during the transition.

## Unity client setup

1. Select the persistent **Fusion Network Root** in the `Home` scene.
2. Add `PlayFabSessionTicketProvider` if it is not already serialized on that
   object. Enter the same PlayFab Title ID in `PlayFab Title Id`.
3. Keep `RoomApiClient` on the same object. It discovers the provider at runtime.
4. For local development, `Enable Anonymous Custom Id Login` may remain enabled.
   It generates a random per-install Custom ID, receives a PlayFab session ticket,
   and sends only that ticket to the backend.
5. For production platform login, disable anonymous Custom ID login and call
   `PlayFabSessionTicketProvider.SetSessionTicket(...)` from the project's real
   PlayFab/Steam/Google login integration after it succeeds.

The provider contains no developer secret. Anonymous Custom ID is a development
on-ramp, not an account-recovery or platform-identity solution; production should
use the title's selected platform login.

## Runtime contract

- `POST /api/rooms` requires the header and no longer accepts `CreatorPlayerId`.
- `GET /api/rooms/{roomCode}` requires the header and returns status only.
- `POST /api/rooms/{roomCode}/join` requires the header plus optional display name,
  then returns a short-lived Fusion ticket.

The ticket is versioned and HMAC-signed. It binds `UserId`, display name, room,
allocation/session, issue/expiry time, and a random nonce. The dedicated server
uses fixed-time signature verification, rejects expired/wrong-room tickets, and
rejects replay or duplicate-user connections for the current session. Reconnect is
therefore intentionally unsupported for now; it needs a separate slot-ownership
and grace-period design.
