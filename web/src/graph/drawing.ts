import Graph from "graphology";
import Sigma from "sigma";
import type { GraphAround } from "../api/client";
import { DISTANT, placePeople, ring, UNCHARTED } from "./layout";

const GLIDE_MS = 650;
/** Half the width of the drawing, in its own units, and the empty edge around it in pixels. */
const HALF_WIDTH = ring(UNCHARTED).radius + 30;
const PADDING = 20;
const LINK_COLORS = { handshake: "#ffd166", met: "#5cc8ff" };

interface PersonOnScreen {
  x: number;
  y: number;
  size: number;
  color: string;
  label: string;
  opacity: number;
  labelVisibility: "auto" | "visible";
  labelPosition: "left" | "right" | "below";
  zIndex: number;
}

interface LinkOnScreen {
  color: string;
}

/** Draws the graph with sigma. It lives as long as the page part it draws in, and only changes when it is told to. */
export class Drawing {
  private readonly graph = new Graph<PersonOnScreen, LinkOnScreen>();
  private readonly sigma;
  private readonly rings: HTMLCanvasElement;
  private glide = 0;
  private around: GraphAround | undefined;
  private main: string | undefined;
  private selected: string | undefined;

  constructor(container: HTMLElement, onSelect: (person: { id: string; name: string } | undefined) => void) {
    this.sigma = new Sigma(this.graph, container, {
      styles: {
        nodes: [
          {
            x: { attribute: "x" },
            y: { attribute: "y" },
            size: { attribute: "size" },
            color: { attribute: "color" },
            opacity: { attribute: "opacity" },
            zIndex: { attribute: "zIndex" },
            label: { attribute: "label" },
            labelVisibility: { attribute: "labelVisibility" },
            labelPosition: { attribute: "labelPosition" },
            labelColor: "#e7ecf6",
            labelSize: 13,
            labelBackgroundColor: "#0a0f1c99",
            labelBackgroundPadding: 3,
            backdropVisibility: { whenState: "isHovered", then: "visible", else: "hidden" },
            backdropColor: "#1c2942",
            backdropShadowColor: "rgba(0,0,0,.6)",
          },
        ],
        edges: [{ size: 1, color: { attribute: "color" }, opacity: 0.5 }],
      },
      settings: {
        itemSizesReference: "screen",
        // Just above the dots of orbit 2, so that names first appear on orbit 1.
        labelRenderedSizeThreshold: 5.1,
        labelDensity: 0.6,
        labelGridCellSize: 150,
        minCameraRatio: 0.02,
        maxCameraRatio: 2.5,
        stagePadding: PADDING,
      },
    });
    // A fixed frame, so that the orbits keep their size whoever is on them.
    this.sigma.setCustomBBox({ x: [-HALF_WIDTH, HALF_WIDTH], y: [-HALF_WIDTH, HALF_WIDTH] });
    this.rings = this.sigma.createCanvas("rings", { beforeLayer: "stage" });
    this.sigma.on("afterRender", () => this.drawRings());
    this.sigma.on("resize", () => this.fitDots());
    this.sigma.on("clickNode", ({ node }) =>
      onSelect({ id: node, name: this.graph.getNodeAttribute(node, "label") }),
    );
    this.sigma.on("clickStage", () => onSelect(undefined));
  }

  show(around: GraphAround) {
    cancelAnimationFrame(this.glide);
    const before = new Map(this.graph.mapNodes((id, { x, y }) => [id, { x, y }] as const));
    const people = placePeople(around, this.pixelsPerUnit());
    const newMain = this.main !== around.main?.id;
    this.around = around;
    this.main = around.main?.id;

    this.graph.clear();
    for (const { id, name, orbit, x, y, size } of people) {
      this.graph.addNode(id, {
        ...(before.get(id) ?? { x, y }),
        size,
        color: ring(orbit).color,
        label: name,
        opacity: orbit === UNCHARTED ? 0.5 : 1,
        labelVisibility: "auto",
        labelPosition: orbit === 0 ? "below" : x < 0 ? "left" : "right",
        zIndex: orbit === 0 ? 2 : orbit === 1 ? 1 : 0,
      });
    }
    for (const { from, to, kind } of around.links) {
      this.graph.addEdge(from, to, { color: LINK_COLORS[kind] });
    }
    this.markSelected();

    if (newMain) {
      void this.sigma.getCamera().animate({ x: 0.5, y: 0.5, ratio: 1 }, { duration: this.duration() });
    }
    this.moveTo(new Map(people.map(({ id, x, y }) => [id, { x, y }])), before);
  }

  /** Keeps the name of the selected person visible. */
  select(id: string | undefined) {
    if (this.selected && this.graph.hasNode(this.selected)) {
      this.graph.setNodeAttribute(this.selected, "labelVisibility", "auto");
    }
    this.selected = id;
    this.markSelected();
  }

  close() {
    cancelAnimationFrame(this.glide);
    this.sigma.kill();
  }

  private markSelected() {
    for (const id of [this.main, this.selected]) {
      if (id && this.graph.hasNode(id)) {
        this.graph.setNodeAttribute(id, "labelVisibility", "visible");
      }
    }
  }

  /** While all orbits are visible. */
  private pixelsPerUnit() {
    const { width, height } = this.sigma.getDimensions();
    return Math.max(0, Math.min(width, height) - 2 * PADDING) / (2 * HALF_WIDTH);
  }

  private fitDots() {
    if (!this.around) {
      return;
    }
    const sizes = new Map(placePeople(this.around, this.pixelsPerUnit()).map(({ id, size }) => [id, size]));
    this.graph.updateEachNodeAttributes((id, person) => ({ ...person, size: sizes.get(id) ?? person.size }), {
      attributes: ["size"],
    });
  }

  private duration() {
    return window.matchMedia("(prefers-reduced-motion: reduce)").matches ? 0 : GLIDE_MS;
  }

  private moveTo(places: Map<string, { x: number; y: number }>, before: Map<string, { x: number; y: number }>) {
    const start = performance.now();
    const duration = this.duration();
    const step = () => {
      const time = duration === 0 ? 1 : Math.min(1, (performance.now() - start) / duration);
      const eased = 1 - (1 - time) ** 3;
      this.graph.updateEachNodeAttributes(
        (id, person) => {
          const to = places.get(id)!;
          const from = before.get(id) ?? to;
          person.x = from.x + (to.x - from.x) * eased;
          person.y = from.y + (to.y - from.y) * eased;
          return person;
        },
        { attributes: ["x", "y"] },
      );
      if (time < 1) {
        this.glide = requestAnimationFrame(step);
      }
    };
    step();
  }

  private drawRings() {
    const { width, height } = this.sigma.getDimensions();
    const pixels = window.devicePixelRatio;
    if (this.rings.width !== Math.round(width * pixels) || this.rings.height !== Math.round(height * pixels)) {
      this.rings.width = Math.round(width * pixels);
      this.rings.height = Math.round(height * pixels);
      this.rings.style.width = `${width}px`;
      this.rings.style.height = `${height}px`;
    }
    const context = this.rings.getContext("2d")!;
    context.setTransform(pixels, 0, 0, pixels, 0, 0);
    context.clearRect(0, 0, width, height);
    if (this.graph.order === 0) {
      return;
    }

    const centre = this.sigma.graphToViewport({ x: 0, y: 0 });
    const one = this.sigma.graphToViewport({ x: 1, y: 0 });
    const scale = Math.hypot(one.x - centre.x, one.y - centre.y);
    context.font = '12px "Segoe UI", system-ui, sans-serif';
    context.textAlign = "center";
    context.textBaseline = "middle";
    for (let orbit = 1; orbit <= DISTANT; orbit++) {
      context.strokeStyle = `${ring(orbit).color}55`;
      context.setLineDash(orbit === DISTANT ? [4, 6] : []);
      context.beginPath();
      context.arc(centre.x, centre.y, ring(orbit).radius * scale, 0, 2 * Math.PI);
      context.stroke();
    }
    for (let orbit = 1; orbit <= DISTANT; orbit++) {
      const text = orbit === DISTANT ? `${DISTANT}+` : String(orbit);
      // Between this orbit and the next one, where nobody stands.
      const y = centre.y - (ring(orbit).radius + 50) * scale;
      const textWidth = context.measureText(text).width + 12;
      context.fillStyle = "#0a0f1ce6";
      context.fillRect(centre.x - textWidth / 2, y - 9, textWidth, 18);
      context.fillStyle = ring(orbit).color;
      context.fillText(text, centre.x, y);
    }
  }
}
