# Status

Where the project stands right now. What was built and when is in the Git history, and the reasons are in [decisions.md](decisions.md).

## Now

The first version is finished, and the owner accepted it on 2026-12-28. What it does is in [overview.md](overview.md#what-it-does-today). It runs on the owner's computer, directly or in a container, and can hold real contacts.

Nothing is being built.

## Next

The owner wants to put the app online, on Azure, for more people. Nothing about it is designed or accepted yet. The planned order:

1. **Design login and roles.** Signing in goes through providers such as Google, and the app only manages permissions. The owner asked for three roles: Administrator (backups and the like), Moderator (adds, changes and deletes people and evidence) and User. A user can be tied to their own person in the graph and add links and evidence there. Those stay unverified until a moderator accepts them.
2. **Write a Data Security Plan** for data protection law (GDPR), such as the right to be forgotten, and check which other legal rules apply. Both can change the design.
3. **Design the hosting**, and how it grows with more people.
4. **Build** login and roles first, then the privacy features, then the hosting.

No real data goes online, including the owner's own contacts, before everything in the security view under [Before the app goes online](design/security.md#before-the-app-goes-online-or-gets-a-second-user) is solved.

Everything else that may come later is in [ideas.md](ideas.md).

## Open questions

- Which public sources should famous people come from (D3)?
- The container has not been tried from a second device yet. That device should not be able to connect to port 5081 at all. Any answer, also an error page, means that the app is exposed.
