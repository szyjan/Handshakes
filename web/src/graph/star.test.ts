import { expect, test, vi } from "vitest";
import { layerStar } from "./star";

test("does not use discard, which leaves the graph empty on Windows", () => {
  vi.stubGlobal("WebGL2RenderingContext", { UNSIGNED_BYTE: 5121 });
  const code = layerStar().glsl.replace(/\/\/.*/g, "");
  expect(code).toContain("vec4 layer_star(");
  expect(code).not.toMatch(/\bdiscard\b/);
});
