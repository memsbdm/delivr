# Issue tracker: GitHub

Issues and PRDs for this repository live as GitHub issues in `memsbdm/delivr`. Use the `gh` CLI for issue operations.

The local clone does not currently have a Git remote configured. Until it does, pass `--repo memsbdm/delivr` to commands that need repository resolution.

## Conventions

- **Create an issue**: `gh issue create --repo memsbdm/delivr --title "..." --body "..."`.
- **Read an issue**: `gh issue view <number> --repo memsbdm/delivr --comments`, including labels when relevant.
- **List issues**: `gh issue list --repo memsbdm/delivr --state open --json number,title,body,labels,comments` with appropriate label and state filters.
- **Comment on an issue**: `gh issue comment <number> --repo memsbdm/delivr --body "..."`.
- **Apply or remove labels**: `gh issue edit <number> --repo memsbdm/delivr --add-label "..."` or `--remove-label "..."`.
- **Close an issue**: `gh issue close <number> --repo memsbdm/delivr --comment "..."`.

Once a GitHub remote is configured, `gh` can infer the repository when run inside the clone and `--repo` becomes optional.

## Skill terminology

- When a skill says **publish to the issue tracker**, create a GitHub issue.
- When a skill says **fetch the relevant ticket**, run `gh issue view <number> --repo memsbdm/delivr --comments`.
