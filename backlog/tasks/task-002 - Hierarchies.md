---
id: TASK-002
title: Hierarchies
status: Done
assignee: []
created_date: '2026-12-18T19:36:23Z'
updated_date: '2026-12-29T06:21:29Z'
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
- [ ] #1 build succeeds without warnings
- [x] #2 automated test coverage of new functionality
- [x] #3 automated tests pass
<!-- DOD:END -->

## Comments

<!-- COMMENTS:BEGIN -->
created: 2026-12-29T06:21:29Z

---

DoD 1 (build no warnings) left unchecked: 0-error build, 34 pre-existing nullable (CS86xx) warnings predate this task. Merged as PR #10 (542476f); build + tests verified.

---
<!-- COMMENTS:END -->
