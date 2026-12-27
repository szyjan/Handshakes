---
name: clarify
description: Ask the questions that matter before work starts. Use when a request for a new feature, a design or a larger change leaves the goal, scope or expected behaviour open, or when the user asks to be interviewed about an idea.
argument-hint: "[idea or feature]"
---

# Clarify before building

Goal: reach a shared, written understanding of what to build. Do not write code while this skill is running.

Topic, if one was given: $ARGUMENTS

1. Read `docs/overview.md`, `docs/decisions.md`, `docs/status.md` and any related code. Never ask what they already answer.
2. List for yourself what is still unknown: who it is for, what problem it solves, what must work in the first version, what is out of scope, what data it handles, what happens when something goes wrong, and how we will know it is done.
3. Ask only questions whose answer would change what gets built. Ask at most three at a time, most important first. For each one:
   - use plain words, and explain any technical term in one sentence
   - offer two or three concrete options, say which you recommend and why
   - accept "I don't know": use your recommendation and record it as an assumption
4. Follow up on answers that are vague or contradict earlier ones. Stop when the remaining unknowns are cheap to change later.
5. Once the feature is concrete enough to describe in a few sentences, give that description to the `security-reviewer` and `performance-reviewer` agents, at the same time and separately, without your own opinion. Check their findings yourself. If one needs a choice from the user, ask it the same way as in step 3. Do this once per feature, and again only if the scope changes a lot.
6. Summarise in this shape and ask the user to confirm it:
   - **Goal**: one sentence
   - **In the first version**
   - **Not in the first version**
   - **Done when**: results the user can check themselves
   - **Security and performance**: what the two reviews found and how the summary deals with it, or that they found nothing
   - **Assumptions**
7. After they confirm, update the docs by following the `update-docs` skill.
