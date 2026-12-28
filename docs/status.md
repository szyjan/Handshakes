# Status

Where the project stands right now.

## Done

- Repository and agent setup, first draft
- Goal and scope of the first version, see [overview.md](overview.md)
- Design criticism, and all choices so far, recorded as D1 to D15 in [decisions.md](decisions.md)
- Build steps in [plan.md](plan.md), and the data model, [logical](data-model-logical.md) and [physical](data-model-physical.md)
- Step 1: the drawing trial. On the owner's computer, sigma.js 4.1.4 drew 10,000 people and 50,000 links at about 100 frames per second
- Step 2: the thin working app, with a database, made-up people, an API and a page that lists them
- Step 3: the graph. People on orbits around a main person that can be changed, the "handshakes only" switch, limits on crowded orbits, and uncharted people
- Step 4: search by part of a name, and the shortest known path that lights up. The graph looks like a night sky
- Step 5: adding, editing and deleting people and links
- Step 6: backup and restore. The app can hold real contacts now, in their own data folder, see [overview.md](overview.md#your-own-data)
- Step 7: photos of people, evidence on links and article previews
- Step 8: merging two people
- Linters and formatters for the backend and the frontend, and a GitHub check that runs everything for each pull request
- Step 10: the app in a container, in Rancher Desktop, with a check on GitHub
- Design documents with five views of the app, see [design](design/README.md)

## In progress

Adding people quickly, one after another: built, and waits for the owner to try it. Details are in [plan.md](plan.md#before-step-9-adding-people-quickly)

## Next

1. Step 11 of the plan: the final check

Step 9, importing files, is postponed (D14).

## Open questions

- Which public sources should version two use?
