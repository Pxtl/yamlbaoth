---
id: TASK-012
title: Deployment Strategy Modes
status: To Do
assignee: []
created_date: '2026-12-18T20:52:11Z'
updated_date: '2026-12-18T20:52:16Z'
labels: []
dependencies:
  - TASK-001
ordinal: 12000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Three deployment strategy modes, unified behind a strategy abstraction:

- **InMemoryMerge** (existing default): the full datasets of both the data
  tree and the target table are loaded into memory and diffed in C# to
  decide insert/update/delete/no-op for each row.
- **Merge**: all of the data for the current table is loaded from the tree
  into the SQL server, then merged *within* the target SQL server (temporary
  tables, table variables, or whatever mechanic the provider offers). The
  decision to insert/update/delete/no-op is handled within the SQL server. The
  YAML data is streamed into the SQL server and the SQL server performs the
  merge analysis.
- **RowReader**: the source data and the target table are each sorted by
  primary key and co-iterated with a two-pointer walk. The YAML data is
  streamed into memory row-by-row, and the corresponding target row (if it
  exists) is also streamed into memory via a forward-only row stream reader
  (eg. SqlDataReader), so the full datasets are not held in memory.

Unifying factor: both Merge and RowReader avoid loading the full tables into
memory (a future upgrade; the full in-memory load is not strictly required -
only the *ability* to avoid it. YAML streaming itself is a later upgrade we do
not need to solve yet). This contrasts with InMemoryMerge, where algorithmically
the full datasets must be loaded into memory.
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
<!-- DOD:END -->
