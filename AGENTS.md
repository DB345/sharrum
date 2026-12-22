# Meridian cloud development

Follow CLAUDE.md for engine constraints, documentation and milestone checks.
For scheduled runs follow docs/CLOUD.md first. Only work on an assigned task.
The coordination branch is meridian-cloud. Never push directly to it.

## Review guidelines

Review the change against its task in docs/CLOUD.md. Check for nondeterministic
ordering, RNG drift, save/load omissions, missing AI behavior, mismatched defines
and schema keys, and simulation logic leaking into client code. Check benchmark
units, repeatability and disabled-mode overhead. Flag tests that silently skip
assertions or change expected results to hide regressions. Flag changes to the
queue, automation permissions, billing or release settings outside task scope.
Give actionable findings with file, failure scenario, and a minimal verification.
Do not claim a build or test ran without evidence.
