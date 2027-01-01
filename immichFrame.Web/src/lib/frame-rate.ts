import { configStore } from '$lib/stores/config.store';
import { get } from 'svelte/store';

// Slow slideshow animations look the same at a fraction of the display's refresh rate, while
// drawing them on every refresh keeps the GPU of low-power frames fully busy.

const MAX_FPS = 30;
const MIN_FPS = 5;
// Above this, the animation would need steps of more than two pixels at MAX_FPS
export const NATIVE_FPS = MAX_FPS * 2;

const DEFAULT_ZOOM_PERCENT = 30;
const DEFAULT_PAN_PERCENT = 10;

/**
 * How much the picture grows, as a part of its size: on its own, and together with the pan, where
 * the zoom is two thirds of that (and starts above 1 to cover the pan).
 */
export const getZoomRange = (zoomPercent = get(configStore).zoomPercent) => {
	const setting = Math.round(Number(zoomPercent));
	const percent = setting > 0 ? Math.min(50, Math.max(5, setting)) : DEFAULT_ZOOM_PERCENT;
	return { zoom: percent / 100, zoomWithPan: ((percent / 100) * 2) / 3 };
};

/**
 * How far the pan moves the picture, as a part of its size, and the scale that keeps the edges of
 * the picture out of view meanwhile: on its own, and as the smallest scale of a zoom with pan.
 */
export const getPanRange = (panPercent = get(configStore).panPercent) => {
	const setting = Math.round(Number(panPercent));
	const percent = setting > 0 ? Math.min(20, Math.max(2, setting)) : DEFAULT_PAN_PERCENT;
	const pan = percent / 100;
	return { pan, scale: 1 + pan, scaleWithZoom: 1 + pan * 1.5 };
};

/** AnimationMaxFps: 0 switches the steps off: the browser draws the zoom and pan on every refresh. */
export const isUnlimited = () => get(configStore).animationMaxFps === 0;

type MotionSettings = {
	imageZoom?: boolean;
	imagePan?: boolean;
	zoomPercent?: number;
	panPercent?: number;
};

/** The limit from the settings. A lower one trades larger steps for less work on slow devices. */
export const getMaxFps = (animationMaxFps = get(configStore).animationMaxFps) => {
	const limit = Math.round(Number(animationMaxFps));
	return limit > 0 ? Math.min(MAX_FPS, Math.max(MIN_FPS, limit)) : MAX_FPS;
};

/**
 * Frame rate at which the zoom and pan move the edge of the picture by about one pixel per frame.
 * (Up to two pixels when zooming in on a face near the opposite edge.)
 */
export const getSmoothFps = (
	seconds: number,
	screenPx = Math.max(window.innerWidth, window.innerHeight) * window.devicePixelRatio,
	settings: MotionSettings = get(configStore)
) => {
	const { imageZoom, imagePan } = settings;
	const { zoom, zoomWithPan } = getZoomRange(settings.zoomPercent);
	const { pan } = getPanRange(settings.panPercent);
	// Part of the screen that the edge travels: half of the zoom, plus the pan. (A pan alone is
	// given one and a half times its travel, the rate it had before its range became a setting.)
	const travel = imageZoom && imagePan ? zoomWithPan / 2 + pan : imageZoom ? zoom / 2 : pan * 1.5;
	// ease-out and ease-in-out reach 1.72x the average speed
	return Math.max(MIN_FPS, Math.ceil((screenPx * travel * 1.72) / seconds));
};

/** The frame rate for a slide of the given length. The same for all its animations, to share redraws. */
export const getSlowAnimationFps = (seconds: number) =>
	Math.min(getMaxFps(), getSmoothFps(seconds));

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
 * Lets the browser move the animation in steps at the given rate: it keeps running the animation
 * and holds each position for one step. The easing of the keyframes still applies, to the stepped
 * progress. Length and delay are rounded to whole steps and the start is put on the clock of the
 * frame loop, so that everything that steps at this rate shares its redraws.
 */
const stepInBrowser = (animation: Animation, fps: number) => {
	const effect = animation.effect;
	if (!effect?.updateTiming) return false;
	const step = 1000 / fps;
	const timing = effect.getComputedTiming();
	const steps = Math.max(1, Math.round(Number(timing.duration ?? 0) / step));
	effect.updateTiming({
		duration: steps * step,
		delay: Math.round((timing.delay ?? 0) / step) * step,
		easing: `steps(${steps}, end)`
	});
	const start = Number(animation.startTime ?? document.timeline.currentTime ?? 0);
	animation.startTime = Math.ceil(start / step) * step;
	return true;
};

let steppedByBrowser = 0;

/**
 * Makes the animations under `element` move in steps at the given rate, and the slides with them:
 * until the returned function is called, the browser steps the slides too, as with ZoomSteps. It
 * then moves everything in one pass, while steps set from the page arrive late when the device is
 * busy. For many small animations that run at once (the confetti): moved on every refresh, they
 * keep a slow device busy however few they are.
 */
export const stepAnimations = (element: Element, fps: number) => {
	const animations = element.getAnimations?.({ subtree: true }) ?? [];
	if (!animations.filter((animation) => stepInBrowser(animation, fps)).length) return;
	steppedByBrowser++;
	return () => {
		steppedByBrowser--;
	};
};

/**
 * Plays the zoom/pan of a slide at the lower frame rate, keeping its duration and easing. Where even
 * MAX_FPS would move the picture by more than two pixels per frame (very short intervals, or short
 * ones on a 4K screen) the browser keeps playing it as is.
 */
export const limitSlideFps = (element: Element, seconds: number) => {
	if (isUnlimited() || getSmoothFps(seconds) > NATIVE_FPS) return;
	const fps = getSlowAnimationFps(seconds);
	// Browsers without getAnimations() keep playing the CSS animation as is.
	for (const animation of element.getAnimations?.() ?? []) {
		const inBrowser = get(configStore).zoomSteps || steppedByBrowser > 0;
		if (inBrowser && stepInBrowser(animation, fps)) continue;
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
