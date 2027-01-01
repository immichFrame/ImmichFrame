import { configStore } from '$lib/stores/config.store';
import { get } from 'svelte/store';

// Slow slideshow animations look the same at a fraction of the display's refresh rate, while
// drawing them on every refresh keeps the GPU of low-power frames fully busy.

const MAX_FPS = 30;
const MIN_FPS = 5;

/**
 * Frame rate at which the zoom and pan move the edge of the picture by about one pixel per frame.
 * (Up to two pixels when zooming in on a face near the opposite edge.)
 */
const getSmoothFps = (seconds: number) => {
	const { imageZoom, imagePan } = get(configStore);
	// Part of the screen that the edge travels: half of the 30% zoom, or of the 20% zoom plus 10% pan
	const travel = imageZoom && imagePan ? 0.2 : 0.15;
	const screenPx = Math.max(window.innerWidth, window.innerHeight) * window.devicePixelRatio;
	// ease-out and ease-in-out reach 1.72x the average speed
	return Math.max(MIN_FPS, Math.ceil((screenPx * travel * 1.72) / seconds));
};

/** The frame rate for a slide of the given length. The same for all its animations, to share redraws. */
export const getSlowAnimationFps = (seconds: number) => Math.min(MAX_FPS, getSmoothFps(seconds));

type Loop = Set<() => boolean>;
const loops = new Map<number, Loop>();

const runLoop = (fps: number, loop: Loop) => {
	const step = 1000 / fps;
	let delay = step - (performance.now() % step);
	// Timers may fire slightly early; don't run twice for the same frame.
	if (delay < step / 2) delay += step;
	window.setTimeout(() => {
		for (const onFrame of loop) {
			// One failing animation must not stop the others
			let active = false;
			try {
				active = onFrame();
			} catch (err) {
				console.error('Animation frame failed:', err);
			}
			if (!active) loop.delete(onFrame);
		}
		if (loop.size) runLoop(fps, loop);
		else loops.delete(fps);
	}, delay);
};

/**
 * Calls `onFrame` at the given rate until it returns false. Everything that runs at the same rate
 * shares one timer, and so a single redraw. Returns a function that stops the calls.
 */
export const startFrameLoop = (fps: number, onFrame: () => boolean) => {
	let loop = loops.get(fps);
	if (!loop) {
		loop = new Set();
		loops.set(fps, loop);
		runLoop(fps, loop);
	}
	loop.add(onFrame);
	return () => {
		loop.delete(onFrame);
	};
};

/**
 * Plays the zoom/pan of a slide at the lower frame rate, keeping its duration and easing. Where even
 * MAX_FPS would move the picture by more than two pixels per frame (very short intervals, or short
 * ones on a 4K screen) the browser keeps playing it as is.
 */
export const limitSlideFps = (element: Element, seconds: number) => {
	if (getSmoothFps(seconds) > MAX_FPS * 2) return;
	const fps = getSlowAnimationFps(seconds);
	// Browsers without getAnimations() keep playing the CSS animation as is.
	for (const animation of element.getAnimations?.() ?? []) {
		const end = Number(animation.effect?.getComputedTiming().endTime ?? 0);
		const startedAt = performance.now() - Number(animation.currentTime ?? 0);
		animation.pause();
		const stop = startFrameLoop(fps, () => {
			if (!element.isConnected) return false;
			const time = Math.min(performance.now() - startedAt, end);
			animation.currentTime = time;
			return time < end;
		});
		// Setting the time would bring back an animation that the page has removed. (Checking
		// playState instead would recalculate the styles on every frame.)
		animation.addEventListener('cancel', stop);
	}
};
