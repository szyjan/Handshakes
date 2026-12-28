# Design documents

Five views of the same app, each answering one question. They show the app as it is built today, and mark what is only planned.

| View | Question it answers |
| :- | :- |
| [Components](components.md) | Which parts is the app made of, and which part uses which? |
| [Processes](processes.md) | What happens, step by step, when the owner does something? What can run at the same time? |
| [Information flow](information-flow.md) | Which data goes where, and where does it stay? |
| [Security](security.md) | What do we protect, from whom, and what is still open? |
| [Infrastructure](infrastructure.md) | What runs on which machine, and what does it need? |

The stored data has its own pages: the [logical](../data-model-logical.md) and [physical](../data-model-physical.md) data models. Reasons for choices are in [decisions.md](../decisions.md).

## Keeping them current

Change a view in the same piece of work that makes it wrong:

| When this changes | Look at |
| :- | :- |
| A folder, class or panel with its own job is added or removed | Components |
| The order of steps in a change, a merge, a backup or a start | Processes |
| Something new is stored, sent, downloaded or read from outside | Information flow and Security |
| Who can reach the app, a check on input, or a limit | Security |
| A port, a folder, a tool that must be installed, or where the app runs | Infrastructure |

The diagrams are text in the Mermaid language, which GitHub draws as pictures. Dashed boxes are planned and do not exist yet.
