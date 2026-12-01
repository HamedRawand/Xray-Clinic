# Release checklist (client + server)

The two programs are updated separately (the client offers its own update, the server is installed by hand), so either can be
ahead of the other. Since the compatibility check was added, each side checks the other when a PC connects.
Do these steps at **every** release, in this order.

## 1. Decide the compatibility numbers (`NasimXray.Shared\Compatibility.cs`)
| Constant | Meaning | Change it when |
|---|---|---|
| `RequiredServerVersion` | the oldest server this client can work with at all (older: sign-in is refused) | the client starts to depend on something an older server does not have (a new endpoint, a changed field) |
| `RecommendedServerVersion` | the server version this client was built with (older: yellow warning, sign-in allowed) | **every release that includes server changes the client uses** — normally the version being released |
| `MinClientVersion` | the oldest client this server works with (older client: it must be updated first) | the server drops or changes something old clients rely on |

Rule of thumb: keep database and API changes **additive** (new columns/fields optional, harmless defaults) so older clients keep working;
raise a constant only when you cannot.

## 2. Put the server requirement in the client release notes
If the new client needs a newer server than the previous client did, the **client** release notes (the GitHub release text) must
contain one line, on its own:

    Requires server: X.Y.Z

The client's update window reads it and keeps **Update now** switched off (with an explanation) until the server it is connected to is at
least that version. Leave the line out when the new client works with the old server.

## 3. The usual steps
Bump versions (both csproj, `installer.iss`, `deploy\server.iss`), regenerate the manual, `dotnet publish` both, Inno Setup for both
installers, commit, then — only after an explicit "yes, publish" — `git push`, `gh release create` + `gh release upload` as two steps
(**server first, client second**), and compare GitHub's asset digests with the local SHA-256.

## 4. At the clinic
Update the **server PC first**, then let the client PCs update. A client that is offered an update while the server is behind will say so.
