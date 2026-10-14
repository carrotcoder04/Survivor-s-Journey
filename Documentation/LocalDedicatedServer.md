# Local dedicated-server development

This prototype runs entirely on one machine:

1. Start the ASP.NET Core Room API on `http://localhost:5080`.
2. In Unity, run **Build > Build Dedicated Server (Windows 64)**.
3. Set `GameServer:LocalServerExecutablePath` outside source control to that executable.
4. Start two client instances and create or join the same room.

The Room API launches a separate headless process with a room code, server ID,
short-lived HMAC server ticket, Fusion region, and callback metadata. The server
validates that ticket before starting Fusion in `GameMode.Server`.

For an end-to-end test, use one backend process, one dedicated-server process
created by the allocator, and two Unity clients. Client instances use
`GameMode.Client`; neither client can create a Fusion session.

Room state is in memory only. Restarting the backend clears existing rooms.
