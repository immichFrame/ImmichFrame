<script lang="ts">
	import { Text } from '@immich/ui';
	import type { GeneralSettings } from '$lib/immichFrameApi';
	import { getMaxFps, getSmoothFps, NATIVE_FPS } from '$lib/frame-rate';

	interface Props {
		settings: GeneralSettings;
	}

	let { settings }: Props = $props();

	// The longer side of common screens, in device pixels
	const SCREENS = [1280, 1920, 2560, 3840];

	const moving = $derived(!!settings.imageZoom || !!settings.imagePan);
	// 0 leaves the zoom and pan to the browser
	const unlimited = $derived(
		Number(settings.animationMaxFps) === 0 && settings.animationMaxFps != null
	);
	const seconds = $derived(Math.max(1, Number(settings.interval) || 45));
	const limit = $derived(getMaxFps(settings.animationMaxFps));
	const rows = $derived(
		SCREENS.map((screen) => {
			// One step per pixel would need this many steps per second
			const smooth = getSmoothFps(seconds, screen, settings);
			// Beyond that the steps would be too large at any limit, and the browser keeps the animation
			if (smooth > NATIVE_FPS) return { screen, fps: 0, step: 0 };
			const fps = Math.min(limit, smooth);
			return { screen, fps, step: Math.max(1, smooth / fps) };
		})
	);
	const firstRough = $derived(rows.find((row) => row.step >= 1.5));
</script>

{#if moving}
	<div class="mb-4 rounded-lg border border-gray-500/40 p-3">
		<Text size="small" fontWeight="medium">Zoom and pan with these settings</Text>
		{#if unlimited}
			<Text size="small" color="muted">
				No frame rate limit: drawn on every screen refresh, smooth on every screen and the most work
				for slow devices.
			</Text>
		{:else}
			<table class="mt-1 text-sm">
				<thead>
					<tr class="text-left opacity-70">
						<th class="pr-6 font-normal">Screen</th>
						<th class="pr-6 font-normal">Frames per second</th>
						<th class="font-normal">Step</th>
					</tr>
				</thead>
				<tbody>
					{#each rows as row (row.screen)}
						<tr>
							<td class="pr-6">{row.screen} px</td>
							<td class="pr-6">{row.fps || 'every screen refresh'}</td>
							<td>{row.fps ? `${row.step.toFixed(1)} px` : 'smooth'}</td>
						</tr>
					{/each}
				</tbody>
			</table>
			<Text size="small" color="muted">
				A step of about one pixel looks smooth.
				{#if firstRough}
					From {firstRough.screen} px on the picture moves in visible jumps: raise the frame rate limit,
					or lower the zoom or pan so that fewer frames are needed.
				{:else}
					A slow device gets less work from a lower frame rate limit, a smaller zoom or a shorter
					pan.
				{/if}
			</Text>
		{/if}
	</div>
{/if}
