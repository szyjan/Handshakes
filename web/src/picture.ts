import { Refused } from "./api/client";

/** The server accepts no larger picture. */
const MAX_BYTES = 2 * 1024 * 1024;

export const PERSON_SIDE = 800;
export const PHOTO_SIDE = 1600;
export const PREVIEW_SIDE = 800;

/**
 * Makes a small JPEG of a picture, the right way up, and gives it as text (base64) to put in a request. Making it again
 * also leaves out what a phone writes in a photo, such as where it was taken.
 */
export async function shrink(file: Blob, longestSide: number): Promise<string> {
  let picture: ImageBitmap;
  try {
    picture = await createImageBitmap(file);
  } catch {
    throw new Refused(
      "The browser cannot open this picture. Photos from an iPhone (HEIC) have to be saved as JPEG first.",
    );
  }
  try {
    const scale = Math.min(1, longestSide / Math.max(picture.width, picture.height));
    const canvas = document.createElement("canvas");
    canvas.width = Math.max(1, Math.round(picture.width * scale));
    canvas.height = Math.max(1, Math.round(picture.height * scale));
    const context = canvas.getContext("2d")!;
    // A JPEG has no transparent parts. They would turn black.
    context.fillStyle = "white";
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.imageSmoothingQuality = "high";
    context.drawImage(picture, 0, 0, canvas.width, canvas.height);
    for (const quality of [0.85, 0.7, 0.5, 0.3]) {
      const small = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, "image/jpeg", quality));
      if (small && small.size <= MAX_BYTES) return await toBase64(small);
    }
  } finally {
    // An open photo takes hundreds of megabytes.
    picture.close();
  }
  throw new Refused("This picture is too large.");
}

const toBase64 = (file: Blob) =>
  new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve((reader.result as string).split(",")[1]!);
    reader.onerror = () => reject(reader.error ?? new Error("The picture could not be read."));
    reader.readAsDataURL(file);
  });

export const fromBase64 = (text: string) => new Blob([Uint8Array.from(atob(text), (letter) => letter.charCodeAt(0))]);

export const pictureUrl = (id: string) => `/api/pictures/${id}`;
