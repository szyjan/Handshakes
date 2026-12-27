import Graph from "graphology";
import Sigma from "sigma";
import { sdfCircle } from "sigma/rendering";
import type { GraphAround, GraphLink } from "../api/client";
import { drawLight, drawSky, LINK_COLORS, traced, type PathLine } from "./background";
import { DISTANT, placePeople, ring, UNCHARTED, type PlacedPerson } from "./layout";
import { placeNames, type Side } from "./names";
import { GLOW, layerStar } from "./star";

const GLIDE_MS = 650;
/** Half the width of the drawing, in its own units, and the empty edge around it in pixels. */
const HALF_WIDTH = ring(UNCHARTED).radius + 30;
const PADDING = 20;
const PATH_DOT = 8;
/** Names start inside the glow, because sigma measures from its edge. */
const NAME_MARGIN = -3;
/** The light takes this long per link, but a long path must not take longer than the maximum. */
const TRACE_MS_PER_LINK = 350;
const TRACE_MAX_MS = 2000;
/** The empty space between a line of light and a star, in pixels, as on a map of constellations. */
const STAR_GAP = 5;

interface PersonOnScreen {
  x: number;
  y: number;
  size: number;
  color: string;
  label: string;
  opacity: number;
  labelVisibility: "auto" | "visible" | "hidden";
  labelBackground: string;
  labelPosition: Side;
  zIndex: number;
}

interface LinkOnScreen {
  color: string;
  opacity: number;
}

const linkKey = (link: GraphLink) => [link.from, link.to].sort().join(" ");

/** Draws the graph with sigma. It lives as long as the page part it draws in, and only changes when it is told to. */
export class Drawing {
  private readonly graph = new Graph<PersonOnScreen, LinkOnScreen>();
  private readonly sigma;
  private readonly sky: HTMLCanvasElement;
  private readonly rings: HTMLCanvasElement;
  private glide = 0;
  private around: GraphAround | undefined;
  private main: string | undefined;
  private trace = 0;
  /** How far the light has come along the path, from 0 to 1. */
  private progress = 0;
  /** The path that is lit now, to notice whether a new answer has the same one. */
  private lit = "";

  constructor(container: HTMLElement, onSelect: (person: { id: string; name: string } | undefined) => void) {
    this.sigma = new Sigma(this.graph, container, {
      primitives: { nodes: { shapes: [sdfCircle()], layers: [layerStar()], label: { margin: NAME_MARGIN } } },
      styles: {
        nodes: [
          {
            x: { attribute: "x" },
            y: { attribute: "y" },
            size: { attribute: "size" },
            color: { attribute: "color" },
            opacity: { whenState: "isHovered", then: 1, else: { attribute: "opacity" } },
            zIndex: { attribute: "zIndex" },
            label: { attribute: "label" },
            labelVisibility: { whenState: "isHovered", then: "visible", else: { attribute: "labelVisibility" } },
            labelPosition: { attribute: "labelPosition" },
            labelColor: "#e7ecf6",
            labelSize: 13,
            labelBackgroundColor: { attribute: "labelBackground" },
            labelBackgroundPadding: 3,
            backdropVisibility: { whenState: "isHovered", then: "visible", else: "hidden" },
            backdropColor: "#1c2942",
            backdropShadowColor: "rgba(0,0,0,.6)",
          },
        ],
        edges: [
          {
            size: 1,
            color: { attribute: "color" },
            opacity: { attribute: "opacity" },
          },
        ],
      },
      settings: {
        itemSizesReference: "screen",
        // Just above the dots of orbit 2, so that names first appear on orbit 1.
        labelRenderedSizeThreshold: 5.1 * GLOW,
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
    this.sky = this.sigma.createCanvas("sky", { beforeLayer: "rings" });
    this.paintSky();
    this.sigma.on("resize", () => {
      this.paintSky();
      this.fitDots();
    });
    this.sigma.on("clickNode", ({ node }) =>
      onSelect({ id: node, name: this.graph.getNodeAttribute(node, "label") }),
    );
    this.sigma.on("clickStage", () => onSelect(undefined));
  }

  /** @param gradually Whether the path lights up from the first person to the last, or all at once. */
  show(around: GraphAround, gradually: boolean) {
    cancelAnimationFrame(this.glide);
    const before = new Map(this.graph.mapNodes((id, { x, y }) => [id, { x, y }] as const));
    const people = placePeople(around, this.pixelsPerUnit());
    const newMain = this.main !== around.main?.id;
    this.around = around;
    this.main = around.main?.id;

    const path = around.path?.links ?? [];
    const onPath = new Set(around.path?.people.map((person) => person.id));
    const target = around.path?.target.id;
    const nameSides = this.nameSides(people);

    this.graph.clear();
    for (const { id, name, orbit, x, y, size } of people) {
      this.graph.addNode(id, {
        ...(before.get(id) ?? { x, y }),
        size: this.dotSize(id, size),
        color: ring(orbit).color,
        label: name,
        opacity: onPath.has(id) || id === target ? 1 : path.length > 0 ? 0.25 : orbit === UNCHARTED ? 0.5 : 1,
        labelVisibility:
          orbit === 0 || onPath.has(id) || id === target ? "visible" : path.length > 0 ? "hidden" : "auto",
        // Behind a name on a path, everyone else has faded already. A background would only dim the path itself.
        labelBackground: path.length > 0 ? "#0a0f1c00" : "#0a0f1c99",
        labelPosition: nameSides.get(id) ?? (orbit === 0 ? "below" : x < 0 ? "left" : "right"),
        zIndex: orbit === 0 || onPath.has(id) || id === target ? 2 : orbit === 1 ? 1 : 0,
      });
    }
    for (const link of around.links) {
      this.graph.addEdgeWithKey(linkKey(link), link.from, link.to, {
        color: LINK_COLORS[link.kind],
        opacity: path.length > 0 ? 0.12 : 0.5,
      });
    }

    if (newMain) {
      void this.sigma.getCamera().animate({ x: 0.5, y: 0.5, ratio: 1 }, { duration: this.duration() });
    }
    this.moveTo(new Map(people.map(({ id, x, y }) => [id, { x, y }])), before);
    // After an edit elsewhere the path is often the same, and must not light up again.
    const lit = JSON.stringify([gradually, path]);
    if (lit === this.lit) {
      this.drawRings();
    } else {
      this.lit = lit;
      cancelAnimationFrame(this.trace);
      this.lightUp(gradually ? path.length : 0);
    }
  }

  close() {
    cancelAnimationFrame(this.glide);
    cancelAnimationFrame(this.trace);
    this.sigma.kill();
  }

  /** Lets the light run along the path without stopping. Without links to run along, the whole path is lit at once. */
  private lightUp(links: number) {
    const duration = this.duration() === 0 ? 0 : Math.min(TRACE_MAX_MS, links * TRACE_MS_PER_LINK);
    const start = performance.now();
    const step = () => {
      const time = duration === 0 ? 1 : Math.min(1, (performance.now() - start) / duration);
      // Starts and ends gently.
      this.progress = time * time * (3 - 2 * time);
      this.drawRings();
      if (time < 1) {
        this.trace = requestAnimationFrame(step);
      }
    };
    step();
  }

  /** People on the path stand out. */
  private dotSize(id: string, size: number) {
    const stands = this.around?.path?.target.id === id || this.around?.path?.people.some((person) => person.id === id);
    return (stands ? Math.max(size, PATH_DOT) : size) * GLOW;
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
    const people = placePeople(this.around, this.pixelsPerUnit());
    const sizes = new Map(people.map(({ id, size }) => [id, size]));
    const nameSides = this.nameSides(people);
    this.graph.updateEachNodeAttributes(
      (id, person) => ({
        ...person,
        size: this.dotSize(id, sizes.get(id) ?? person.size),
        labelPosition: nameSides.get(id) ?? person.labelPosition,
      }),
      { attributes: ["size", "labelPosition"] },
    );
  }

  /** On which side of their star the people on the path have their names, while all orbits are visible. */
  private nameSides(people: PlacedPerson[]) {
    const placed = new Map(people.map((person) => [person.id, person]));
    const pixels = this.pixelsPerUnit();
    return placeNames(
      (this.around?.path?.people ?? []).map(({ id, name }) => {
        const { x, y, size } = placed.get(id)!;
        return { id, name, x: x * pixels, y: -y * pixels, radius: this.dotSize(id, size) + NAME_MARGIN };
      }),
    );
  }

  private duration() {
    return window.matchMedia("(prefers-reduced-motion: reduce)").matches ? 0 : GLIDE_MS;
  }

  private moveTo(places: Map<string, { x: number; y: number }>, before: Map<string, { x: number; y: number }>) {
    const start = performance.now();
    const moves = [...places].some(([id, to]) => {
      const from = before.get(id);
      return from !== undefined && (from.x !== to.x || from.y !== to.y);
    });
    const duration = moves ? this.duration() : 0;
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
    const context = prepare(this.rings, width, height);
    if (!context) {
      return;
    }
    context.clearRect(0, 0, width, height);
    if (this.graph.order === 0) {
      return;
    }

    const centre = this.sigma.graphToViewport({ x: 0, y: 0 });
    const one = this.sigma.graphToViewport({ x: 1, y: 0 });
    const scale = Math.hypot(one.x - centre.x, one.y - centre.y);
    context.lineWidth = 1;
    context.font = '12px "Segoe UI", system-ui, sans-serif';
    context.textAlign = "center";
    context.textBaseline = "middle";
    for (let orbit = 1; orbit <= DISTANT; orbit++) {
      context.strokeStyle = `${ring(orbit).color}38`;
      context.setLineDash(orbit === DISTANT ? [4, 6] : []);
      context.beginPath();
      context.arc(centre.x, centre.y, ring(orbit).radius * scale, 0, 2 * Math.PI);
      context.stroke();
    }
    for (let orbit = 1; orbit <= DISTANT; orbit++) {
      const text = orbit === DISTANT ? `${DISTANT}+` : String(orbit);
      // Between this orbit and the next one, where nobody stands.
      const y = centre.y - (ring(orbit).radius + 50) * scale;
      context.fillStyle = ring(orbit).color;
      context.fillText(text, centre.x, y);
    }
    for (const line of traced(this.pathOnScreen(), this.progress)) {
      drawLight(context, line);
    }
  }

  /** The lines of the path in pixels, ending just before the stars. */
  private pathOnScreen(): PathLine[] {
    const lines: PathLine[] = [];
    for (const { from, to, kind } of this.around?.path?.links ?? []) {
      const one = this.starOnScreen(from);
      const other = this.starOnScreen(to);
      const distance = Math.hypot(other.x - one.x, other.y - one.y);
      if (distance === 0) {
        continue;
      }
      const at = (pixels: number) => ({
        x: one.x + ((other.x - one.x) * pixels) / distance,
        y: one.y + ((other.y - one.y) * pixels) / distance,
      });
      lines.push({
        // Stars can stand close together. There must still be a line between them.
        from: at(Math.min(one.radius, distance / 4)),
        to: at(distance - Math.min(other.radius, distance / 4)),
        kind,
      });
    }
    return lines;
  }

  private starOnScreen(id: string) {
    const { x, y, size } = this.graph.getNodeAttributes(id);
    return { ...this.sigma.graphToViewport({ x, y }), radius: this.sigma.scaleSize(size) / GLOW + STAR_GAP };
  }

  private paintSky() {
    const { width, height } = this.sigma.getDimensions();
    const context = prepare(this.sky, width, height);
    if (context) {
      drawSky(context, width, height);
    }
  }
}

/** Gives a canvas the size of the window, sharp on every screen. */
function prepare(canvas: HTMLCanvasElement, width: number, height: number) {
  const pixels = window.devicePixelRatio;
  if (canvas.width !== Math.round(width * pixels) || canvas.height !== Math.round(height * pixels)) {
    canvas.width = Math.round(width * pixels);
    canvas.height = Math.round(height * pixels);
    canvas.style.width = `${width}px`;
    canvas.style.height = `${height}px`;
  }
  const context = canvas.getContext("2d");
  context?.setTransform(pixels, 0, 0, pixels, 0, 0);
  return context;
}
