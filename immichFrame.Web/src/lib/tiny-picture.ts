// Width of the copy. At 96 pixels a blur of BLUR_PX is as strong as a CSS blur of 16 pixels
// on a picture about 1000 pixels wide.
const TINY_PX = 96;
const BLUR_PX = 1.2;
// Without canvas filters (older Safari) a smaller copy is stretched instead, which is coarser
const FALLBACK_PX = 32;
// The copy is drawn into its canvas at this width. Stretched from TINY_PX straight to the screen,
// its pixels would show as steps.
const SMOOTH_PX = 160;

const drawScaled = (canvas: HTMLCanvasElement, source: CanvasImageSource, w: number, h: number) => {
	canvas.width = w;
	canvas.height = h;
	const context = canvas.getContext('2d');
	if (!context) return;
	context.imageSmoothingQuality = 'high';
	context.drawImage(source, 0, 0, w, h);
};

// Pictures being loaded, so that the panels of one slide share the work
const loading = new Map<string, Promise<HTMLCanvasElement>>();

const loadTinyPicture = async (src: string) => {
	const image = new Image();
	image.src = src;
	await image.decode();
	const ratio = image.naturalHeight / image.naturalWidth;
	const tiny = document.createElement('canvas');
	const context = tiny.getContext('2d');
	if (!context || !('filter' in context)) {
		drawScaled(tiny, image, FALLBACK_PX, Math.max(1, Math.round(FALLBACK_PX * ratio)));
		return tiny;
	}
	const w = TINY_PX;
	const h = Math.max(1, Math.round(TINY_PX * ratio));
	const small = document.createElement('canvas');
	drawScaled(small, image, w, h);
	// The edges are repeated outwards, otherwise the blur would fade to transparent there
	const pad = Math.ceil(BLUR_PX * 3);
	const padded = document.createElement('canvas');
	padded.width = w + 2 * pad;
	padded.height = h + 2 * pad;
	const paddedContext = padded.getContext('2d');
	if (!paddedContext) return small;
	paddedContext.drawImage(small, 0, 0, padded.width, padded.height);
	paddedContext.drawImage(small, 0, 0, 1, h, 0, pad, pad, h);
	paddedContext.drawImage(small, w - 1, 0, 1, h, w + pad, pad, pad, h);
	paddedContext.drawImage(small, 0, 0, w, 1, pad, 0, w, pad);
	paddedContext.drawImage(small, 0, h - 1, w, 1, pad, h + pad, w, pad);
	paddedContext.drawImage(small, pad, pad);
	tiny.width = w;
	tiny.height = h;
	context.filter = `blur(${BLUR_PX}px)`;
	context.drawImage(padded, -pad, -pad);
	return tiny;
};

const getTinyPicture = (src: string) => {
	let picture = loading.get(src);
	if (!picture) {
		picture = loadTinyPicture(src).finally(() => loading.delete(src));
		loading.set(src, picture);
	}
	return picture;
};

/**
 * Draws a tiny version of the picture that looks blurred when stretched to full size. Unlike CSS
 * blur it is computed once per picture.
 */
export const drawTinyPicture = (canvas: HTMLCanvasElement, src: string) => {
	if (!src) return;
	getTinyPicture(src)
		.then((tiny) => {
			const height = Math.max(1, Math.round((SMOOTH_PX * tiny.height) / tiny.width));
			drawScaled(canvas, tiny, SMOOTH_PX, height);
		})
		.catch((err) => console.warn('Failed to blur the picture:', err));
};

type TinyPictureEdge = {
	src: string;
	edge: 'left' | 'right' | 'top' | 'bottom';
	/** How much of the picture's width (left, right) or height (top, bottom) to draw, 0 to 1 */
	share: number;
};

/**
 * Draws the part of the tiny picture along one edge, mirrored, so that it continues the picture
 * outwards when placed beside that edge.
 */
export const drawTinyPictureEdge = (
	canvas: HTMLCanvasElement,
	{ src, edge, share }: TinyPictureEdge
) => {
	if (!src || !(share > 0)) return;
	getTinyPicture(src)
		.then((tiny) => {
			const across = edge == 'top' || edge == 'bottom';
			const sourceWidth = across ? tiny.width : Math.max(1, tiny.width * share);
			const sourceHeight = across ? Math.max(1, tiny.height * share) : tiny.height;
			const width = SMOOTH_PX;
			const height = Math.max(1, Math.round((SMOOTH_PX * tiny.height) / tiny.width));
			canvas.width = across ? width : Math.max(1, Math.round(width * share));
			canvas.height = across ? Math.max(1, Math.round(height * share)) : height;
			const context = canvas.getContext('2d');
			if (!context) return;
			context.imageSmoothingQuality = 'high';
			if (across) {
				context.translate(0, canvas.height);
				context.scale(1, -1);
			} else {
				context.translate(canvas.width, 0);
				context.scale(-1, 1);
			}
			context.drawImage(
				tiny,
				edge == 'right' ? tiny.width - sourceWidth : 0,
				edge == 'bottom' ? tiny.height - sourceHeight : 0,
				sourceWidth,
				sourceHeight,
				0,
				0,
				canvas.width,
				canvas.height
			);
		})
		.catch((err) => console.warn('Failed to blur the picture:', err));
};
