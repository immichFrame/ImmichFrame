<script lang="ts">
	import { onDestroy, onMount } from 'svelte';
	import { getSlowAnimationFps, startFrameLoop } from '$lib/frame-rate';
	import { ProgressBarLocation, ProgressBarStatus } from './progress-bar.types';

	interface Props {
		autoplay?: boolean;
		status?: ProgressBarStatus;
		location?: ProgressBarLocation;
		hidden?: boolean;
		duration?: number;
		onDone: () => void | Promise<void>;
		onPlaying?: () => void;
		onPaused?: () => void;
	}

	let {
		autoplay = false,
		status = $bindable(ProgressBarStatus.Paused),
		location = ProgressBarLocation.Bottom,
		hidden = false,
		duration = 5,
		onDone,
		onPlaying = () => {},
		onPaused = () => {}
	}: Props = $props();

	// Progress (0-1) shown by the bar; only kept up to date while the bar is visible.
	let shown = $state(0);
	let playing = $state(false);

	// Progress at the moment of the last play/pause, and what is needed to continue from there.
	let base = 0;
	let startedAt = 0;
	let length = 0;
	let doneTimer: number | undefined;
	let completed = false;

	const getProgress = () =>
		playing ? Math.min(1, base + (performance.now() - startedAt) / length) : base;

	const stop = (progress: number) => {
		clearTimeout(doneTimer);
		document.removeEventListener('visibilitychange', finish);
		playing = false;
		base = shown = progress;
		if (progress < 1) completed = false;
	};

	const finish = () => {
		// Don't advance the slideshow in the background; continue once the page is visible again.
		if (document.hidden) {
			document.addEventListener('visibilitychange', finish, { once: true });
			return;
		}
		stop(1);
		completed = true;
		void Promise.resolve(onDone()).catch((err) => {
			console.error('ProgressBar onDone failed:', err);
		});
	};

	$effect(() => {
		if (hidden || !playing) return;
		shown = getProgress();
		return startFrameLoop(getSlowAnimationFps(duration), () => {
			shown = getProgress();
			return shown < 1;
		});
	});

	onDestroy(() => stop(0));

	onMount(async () => {
		if (autoplay) {
			await play();
		}
	});

	export const play = async () => {
		status = ProgressBarStatus.Playing;
		onPlaying();
		stop(getProgress());
		if (completed) return;
		length = duration * 1000;
		startedAt = performance.now();
		playing = true;
		doneTimer = window.setTimeout(finish, length * (1 - base));
	};

	export const pause = async () => {
		status = ProgressBarStatus.Paused;
		onPaused();
		stop(getProgress());
	};

	export const restart = async (autoplay: boolean) => {
		stop(0);

		if (autoplay) {
			await play();
		}
	};

	export const reset = async () => {
		status = ProgressBarStatus.Paused;
		stop(0);
	};
</script>

{#if !hidden}
	<span
		id="progressbar"
		class="fixed left-0 w-full origin-left h-[3px] bg-frame-primary z-1000
		{location == ProgressBarLocation.Top ? 'top-0' : 'bottom-0'}"
		style:transform={`scaleX(${shown})`}
	></span>
{/if}
