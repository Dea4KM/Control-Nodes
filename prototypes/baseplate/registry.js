// Add one entry per isolated experiment. Paths are relative to baseplate/index.html.
window.PROTOTYPE_REGISTRY = [
  {
    id: "node-field",
    title: "Node Field",
    category: "FOUNDATION",
    status: "IN TEST",
    description: "A spatial graph surface for testing nodes, connectors, dragging, camera movement and zoom.",
    objective: "Validate the basic graph feel: node placement, readable labels, connector behavior, camera movement and anchored zoom.",
    tags: ["CANVAS", "NODES", "CAMERA", "CONNECTORS"],
    src: "../experiments/node-field/index.html"
  },
  {
    id: "blank-surface",
    title: "Blank Surface",
    category: "SCRATCHPAD",
    status: "IN TEST",
    description: "An empty, responsive stage for testing a single visual or interaction idea without starter components.",
    objective: "Use this surface when an experiment should begin with no existing layout, nodes or controls.",
    tags: ["EMPTY", "RESPONSIVE", "SCRATCH"],
    src: "../experiments/blank-surface/index.html"
  }
];
