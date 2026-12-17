# Asset Pipeline

## Before adding an asset

Record its source, creator/vendor, license, attribution requirements, original URL or package name, date acquired and any modification made. Do not add assets with unclear redistribution rights.

## Source and imported data

Keep source assets in assets/ when licensing permits. Let Godot generate import cache under .godot/; do not commit the cache. Treat .import and .uid metadata according to the resource-reference workflow, not as universally disposable files.

## Naming and organization

Use descriptive lowercase snake_case file names and group by asset category or feature when useful. Avoid renaming vendor files unless the task includes a controlled migration and source/license information remains intact.

## Changes and review

For asset updates, inspect visual/audio output in Godot, verify import settings and affected scene/resource references, and include before/after evidence for material changes.
