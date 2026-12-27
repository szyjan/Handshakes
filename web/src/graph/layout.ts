import type { GraphAround } from "../api/client";

export const DISTANT = 7;
/** The place outside the orbits for uncharted people. */
export const UNCHARTED = 8;

/** People stand on three lanes in turn, so that a crowded orbit has more room for dots and names. */
const LANES = 3;

interface Ring {
  /** The distance from the centre to the middle of the ring. */
  radius: number;
  /** How far people may be from the middle, so that a crowded orbit spreads out over a band. */
  band: number;
  color: string;
  dotSize: number;
}

const MAIN_SIZE = 15;

/** The main person, orbits 1 to 7 and the uncharted ring. */
const RINGS: Ring[] = [
  { radius: 0, band: 0, color: "#ffffff", dotSize: MAIN_SIZE },
  { radius: 125, band: 22, color: "#ffd166", dotSize: 7 },
  { radius: 215, band: 25, color: "#ffa95c", dotSize: 5 },
  { radius: 305, band: 28, color: "#ff7f7f", dotSize: 4.2 },
  { radius: 395, band: 28, color: "#e07be0", dotSize: 3.6 },
  { radius: 485, band: 28, color: "#9b8cff", dotSize: 3.2 },
  { radius: 575, band: 28, color: "#5aa9ff", dotSize: 3 },
  { radius: 680, band: 32, color: "#8fa0c4", dotSize: 3.2 },
  { radius: 780, band: 24, color: "#7d8aa5", dotSize: 2.4 },
];

export function ring(orbit: number): Ring {
  const found = RINGS[orbit];
  if (!found) {
    throw new Error(`There is no orbit ${orbit}.`);
  }
  return found;
}

export interface PlacedPerson {
  id: string;
  name: string;
  /** 0 is the main person, 1 to 7 are the orbits, and 8 is uncharted. */
  orbit: number;
  x: number;
  y: number;
  size: number;
}

/**
 * Gives everyone in the answer a place. The same answer always gives the same places.
 * Dots are measured in pixels, so their size depends on how many pixels one unit of the drawing has.
 */
export function placePeople(graph: GraphAround, pixelsPerUnit: number): PlacedPerson[] {
  if (!graph.main) {
    return [];
  }
  const rings = [
    ...graph.orbits.map((orbit) => ({ orbit: orbit.distance, people: orbit.people })),
    { orbit: UNCHARTED, people: graph.uncharted.people },
  ];
  return [
    { ...graph.main, orbit: 0, x: 0, y: 0, size: Math.min(MAIN_SIZE, 45 * pixelsPerUnit) },
    ...rings.flatMap(({ orbit, people }) => {
      const { radius: middle, band, dotSize } = ring(orbit);
      const lanes = people.length > 12;
      // With lanes, one or two places may stay empty, so that the last person is not on the lane of the first.
      const places = lanes ? Math.ceil(people.length / LANES) * LANES : people.length;
      // On a crowded orbit or a small screen the dots shrink, so that they do not touch.
      const step = (2 * Math.PI * (middle - band)) / places;
      const nearest = lanes ? Math.min(step * LANES, Math.hypot(step, band)) : step;
      const size = Math.min(dotSize, nearest * 0.4 * pixelsPerUnit);
      return people.map((person, i) => {
        const lane = lanes ? (i % LANES) - 1 : 0;
        const radius = middle + lane * band;
        const angle = (i / places) * 2 * Math.PI - Math.PI / 2;
        return {
          ...person,
          orbit,
          x: Math.cos(angle) * radius,
          y: Math.sin(angle) * radius,
          size,
        };
      });
    }),
  ];
}
