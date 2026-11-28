# Domain documentation

This is a single-context repository. The starter has no product-specific domain yet; authentication is an example feature, not a complete product vocabulary.

## Guidance

- Read `CONTEXT.md` and `docs/backend-architecture.md` before naming or placing new concepts.
- Use the glossary's vocabulary consistently; do not introduce synonyms for an existing concept without a reason.
- Read relevant records in `docs/adr/` before changing a decision they cover.
- If a proposed change conflicts with an accepted ADR, surface the conflict and supersede the ADR rather than silently rewriting history.
- If a required concept is absent from `CONTEXT.md`, reconsider whether it belongs or note the vocabulary gap for a domain-design discussion.

Keep framework terminology out of the domain vocabulary. Names such as endpoint, request, `DbContext`, migration, claim, and cookie belong to outer layers unless they are genuinely part of the business language.

When this starter is adapted to a product, update `CONTEXT.md` with the real ubiquitous language, important invariants, and deliberately avoided terms.
