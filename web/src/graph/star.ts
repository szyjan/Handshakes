import type { FragmentLayer } from "sigma/rendering";

/** How much larger a star is with its glow than without it. */
export const GLOW = 1.8;

/** Paints a person as a star: a bright middle, its own color around that, and a soft glow. */
export function layerStar(): FragmentLayer {
  return {
    name: "star",
    uniforms: [],
    attributes: [
      {
        name: "starColor",
        size: 4,
        type: WebGL2RenderingContext.UNSIGNED_BYTE,
        normalized: true,
        source: "color",
      },
    ],
    // context.uv goes from 0 in the middle to 1 at the edge of the glow.
    glsl: /* glsl */ `
vec4 layer_star(vec4 v_starColor) {
  float d = length(context.uv);
  float edge = ${(1 / GLOW).toFixed(3)};
#ifdef PICKING_MODE
  // Only the star itself reacts to the mouse, and not its glow, which can reach over a neighbour.
  // Sigma drops points this far outside right after the layers. Using "discard" here instead
  // makes Direct3D on Windows fail, and then nothing is drawn at all.
  if (d > edge + 2.0 * context.pixelToUV) context.sdf = 1000.0;
#endif
  float body = 1.0 - smoothstep(edge * 0.55, edge, d);
  float glow = 0.5 * pow(max(0.0, 1.0 - d), 1.6);
  float middle = 1.0 - smoothstep(0.0, edge * 0.8, d);
  vec3 color = mix(v_starColor.rgb, vec3(1.0), 0.75 * middle);
  return vec4(color, clamp(max(body, glow), 0.0, 1.0));
}
`,
  };
}
