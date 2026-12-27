import { useEffect, useRef, useState } from "react";
import type { GraphAround, GraphPerson } from "../api/client";
import { Drawing } from "./drawing";

interface Props {
  graph: GraphAround;
  selectedId?: string;
  /** Must stay the same function, or the drawing starts again. */
  onSelect: (person: GraphPerson | undefined) => void;
}

export function GraphCanvas({ graph, selectedId, onSelect }: Props) {
  const container = useRef<HTMLDivElement>(null);
  const drawing = useRef<Drawing>(undefined);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    try {
      drawing.current = new Drawing(container.current!, onSelect);
    } catch (error) {
      console.error(error);
      setFailed(true);
    }
    return () => {
      drawing.current?.close();
      drawing.current = undefined;
    };
  }, [onSelect]);

  useEffect(() => drawing.current?.show(graph), [graph, onSelect]);
  useEffect(() => drawing.current?.select(selectedId), [selectedId, onSelect]);

  return (
    <div className="graph">
      <div ref={container} className="drawing" role="img" aria-label="People on orbits around the main person" />
      {failed && <p role="alert">This browser could not draw the graph. Check that WebGL is switched on.</p>}
    </div>
  );
}
