---
id: TASK-017
title: Type-specific relation wrappers over the From/To base
status: To Do
assignee: []
created_date: 2026-12-31T16:50:52Z
updated_date: 2026-12-31T16:50:52Z
labels: []
dependencies:
  - TASK-014
type: feature
ordinal: 17000
---

## Description
<!-- SECTION:DESCRIPTION:BEGIN -->
Introduce type-specific **serialized** relation representations over the shared From/To base object.

The base From/To object carries the "tuple" logic: the relation's `From`/`To` column mapping and the tuple construction. Each relation type gets a thin wrapper that reuses that logic but serializes with names specific to the relation type, so the data-tree / ybds form is type-specific while the implementation is shared:
- **Child** (parent/child) relations: serialize as `Child` / `Parent` (replacing the current `From` / `To`).
- **Inter-ybds** relations: serialize as `This` / `Target` (see TASK-004).

TASK-014 deliberately uses the base From/To object directly; this task layers the type-specific wrappers on top without changing the tuple logic. Deferred from TASK-014 per review.
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
<!-- DOD:END -->
