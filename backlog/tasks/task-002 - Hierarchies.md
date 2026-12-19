---
id: TASK-002
title: Hierarchies
status: In Progress
assignee:
  - pxtl-clod
created_date: '2026-12-18T19:36:23Z'
updated_date: '2026-12-19T01:19:32Z'
labels: []
dependencies:
  - TASK-001
type: feature
ordinal: 2000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The ybind file can declare a table as a "child" of a given table, listing a column or tuple of columns on source and dest to join upon.  The declaration of a "child" will contain a "table" but some settings will be invalid depending on the parent, eg you can't use any file or dir things unless the parent has a unique is-directory.

The "child" declaration will also provide column-bindings.  In addition to a table member, the child will have a "relation" member that maps the parent (local) keys to forign (child) keys using "from" column-name tuple and a "to" column-name-tuple.

The children will appear in the parent table's ybds files as children of their respective rows.

The children will not have any columns that are present in the "relation" emitted as fields in their child yaml object, instead it's implied that the value is coming from the parent.

When deploying, yamlbaoth will iterate across all dataset files containing children and convert them into a single flattened list of table-data for the given child table, ordered by PK.  yamlbaoth deploys per-table *not* per-file.  This list may be in-memory or may be a temporary file, that's an implementation/strategy detail.
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] build succeeds without warnings
- [ ] automated test coverage of new functionality
- [ ] automated tests pass
- [ ] committed, pushed, PR created, reviewed, and merged
<!-- DOD:END -->
