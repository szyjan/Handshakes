import { useEffect, useRef, useState } from "react";
import type { GraphAround, Named } from "../api/client";
import { Drawing } from "./drawing";

interface Props {
  graph: GraphAround;
  /** Whether a path lights up from the first person to the last, or all at once. */
  gradually: boolean;
  /** Must stay the same function, or the drawing starts again. */
  onSelect: (person: Named | undefined) => void;
}

export function GraphCanvas({ graph, gradually, onSelect }: Props) {
  const container = useRef<HTMLDivElement>(null);
  const drawing = useRef<Drawing>(undefined);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    try {
      drawing.current = new Drawing(container.current!, onSelect);
    } catch (error) {
      console.error(error);
      // Only the attempt itself can show that this browser cannot draw.
      // eslint-disable-next-line react-hooks/set-state-in-effect
      setFailed(true);
    }
    return () => {
      drawing.current?.close();
      drawing.current = undefined;
    };
  }, [onSelect]);

  useEffect(() => drawing.current?.show(graph, gradually), [graph, gradually, onSelect]);

  return (
    <div className="graph">
      <div ref={container} className="drawing" role="img" aria-label="People on orbits around the main person" />
      {failed && <p role="alert">This browser could not draw the graph. Check that WebGL is switched on.</p>}
    </div>
  );
}
