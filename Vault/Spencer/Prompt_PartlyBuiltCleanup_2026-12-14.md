Run Wave 1 of `Vault/Specs/PartlyBuiltCleanup_Run.md` in the Stitch_Punk repo (C:\Users\spenc\Documents\GitHub\Stitch_Punk). Read that file first, then CLAUDE.md.

- If `/worktree-run` and the `spec-lead` agent are available in this session, use them: one spec-lead per Wave 1 track (pbc-tc, pbc-cl, pbc-zc, pbc-docs), lead models as the track table says, workers on sonnet.
- If they are not (the session started in another folder), run it by hand: read `.claude/agents/spec-lead.md`, `worker.md` and `.claude/skills/worktree-run/SKILL.md`, and do what they say with stand-in agents. Spawn each lead as an Agent with `isolation: "worktree"` and the track's model, and paste spec-lead.md's rules and the worker brief checklist into its prompt. You answer the leads' gate requests yourself through Unity MCP, one at a time, as the skill's "While running" section describes. Use absolute paths, since the shell's working directory may reset to another repo.

Run the preflight in section 2 first. Do not start Wave 2: its owner questions (section 5) are unanswered. Never merge without my word; tell me when a track is ready to review. Unity is open on the stage; never bring it to the front.
