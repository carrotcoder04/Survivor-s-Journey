// Removed: the dedicated server no longer receives the backend's global server-ticket secret, so it
// cannot (and does not need to) verify its own ticket. Callbacks now use a room-scoped credential
// delivered through the process environment (see DedicatedServerLaunchOptions). This file is kept
// empty only because file deletion was not permitted in the session that made the change; delete it.
