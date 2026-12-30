---
id: TASK-013
title: Resolve build warnings (nullable reference warnings)
status: Done
assignee: []
created_date: '2026-12-30T01:01:01Z'
updated_date: '2026-12-30T05:03:01Z'
labels: []
dependencies: []
priority: high
type: chore
ordinal: 13000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The build currently emits 34 nullable-reference warnings (CS8602 possibly-null dereference, CS8604 possibly-null argument, CS8620 List<string?> vs IReadOnlyList<string> nullability mismatch) across YbindParser, Ybind, PkKey, Deployer, Exporter, DatabaseFactory, DataTreeReader, DataTreeWriter, and the tests. The project DoD requires "build succeeds without warnings", so these must be resolved. Fix each at the source (null-forgiving operator where provably non-null, a guard where a null is a real error, or a nullable parameter/collection type where null is a valid value); do not suppress via #pragma warning disable or NoWarn.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 dotnet build completes with 0 warnings
- [x] #2 dotnet test passes with no new failures
- [x] #3 No warning is suppressed with #pragma warning disable or NoWarn; each is resolved at the source
<!-- AC:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [x] #1 build succeeds without warnings
- [x] #2 automated test coverage of new functionality
- [x] #3 automated tests pass
<!-- DOD:END -->
