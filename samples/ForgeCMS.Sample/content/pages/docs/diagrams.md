---
title: Diagrams
order: 3
description: One Mermaid diagram rendered in the browser and one PlantUML diagram rendered by Kroki on the server.
---
Mermaid renders in the browser:

```mermaid
flowchart LR
  Visitor --> Sample --> Content
```

PlantUML renders on the server through Kroki:

```plantuml
@startuml
Visitor -> Sample: GET /docs/diagrams/
Sample -> Kroki: PlantUML source
Kroki --> Sample: SVG
@enduml
```
