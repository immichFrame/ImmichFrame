<script lang="ts">
	import { getPanRange, getZoomRange, limitSlideFps } from '$lib/frame-rate';
	import { untrack } from 'svelte';
	import {
		type AlbumResponseDto,
		type AssetResponseDto,
		type AssetFaceResponseDto
	} from '$lib/immichFrameApi';
	import { isVideoAsset } from '$lib/constants/asset-type';
	import { decodeBase64 } from '$lib/utils';
	import { thumbHashToDataURL } from 'thumbhash';
	import { transparentPictures } from '$lib/picture-alpha';
	import AssetInfo from '$lib/components/elements/asset-info.svelte';
	import ImageOverlay from '$lib/components/elements/imageoverlay/image-overlay.svelte';

	interface Props {
		asset: [
			url: string,
			asset: AssetResponseDto,
			faces: AssetFaceResponseDto[],
			albums: AlbumResponseDto[]
		];
		showLocation: boolean;
		showPhotoDate: boolean;
		showImageDesc: boolean;
		showPeopleDesc: boolean;
		showTagsDesc: boolean;
		showAlbumName: boolean;
		imageFill: boolean;
		imageZoom: boolean;
		imagePan: boolean;
		interval: number;
		split: boolean;
		showInfo: boolean;
		playAudio: boolean;
		onVideoWaiting?: () => void;
		onVideoPlaying?: () => void;
		onAssetError?: () => void;
	}

	let {
		asset,
		showLocation,
		showPhotoDate,
		showImageDesc,
		showPeopleDesc,
		showTagsDesc,
		showAlbumName,
		imageFill,
		imageZoom,
		imagePan,
		interval,
		split,
		showInfo = $bindable(false),
		playAudio,
		onVideoWaiting = () => {},
		onVideoPlaying = () => {},
		onAssetError = () => {}
	}: Props = $props();

	let debug = false;
	const isVideo = $derived(isVideoAsset(asset[1]));

	// Re-evaluate only when the asset changes; keep the interval stable for the
	// lifetime of the current asset so zoom/pan animations don't restart.
	const animationDuration = $derived.by(() => {
		void asset[1].id;
		return untrack(() => interval);
	});

	let videoElement = $state<HTMLVideoElement | null>(null);

	$effect(() => {
		asset[0];
		return () => {
			if (videoElement) {
				videoElement.pause();
				videoElement.src = '';
				videoElement.removeAttribute('src');
				videoElement.srcObject = null;
				videoElement.load();
			}
		};
	});

	// Once the picture covers the whole slide, drawing the background under it is wasted work
	let slideWidth = $state(0);
	let slideHeight = $state(0);
	let boxWidth = $state(0);
	let boxHeight = $state(0);
	let pictureRatio = $state(0);
	// The background shows through a transparent picture, so it has to stay whole
	const pictureOpaque = $derived(!transparentPictures.has(asset[0]));
	// The size at which the picture is drawn, once it is known
	const pictureSize = $derived.by(() => {
		if (!pictureRatio || !boxWidth || !boxHeight) return { width: 0, height: 0 };
		if (imageFill) return { width: boxWidth, height: boxHeight };
		// Without imageFill the picture can be smaller than its box
		return {
			width: Math.min(boxWidth, boxHeight * pictureRatio),
			height: Math.min(boxHeight, boxWidth / pictureRatio)
		};
	});
	// What the picture leaves free of the slide on each side
	const backgroundGap = $derived.by(() => {
		const known = pictureOpaque && pictureSize.width > 0 && slideWidth > 0 && slideHeight > 0;
		const free = (slide: number, picture: number) =>
			known && slide - picture >= 1 ? (slide - picture) / 2 : 0;
		return {
			known,
			x: free(slideWidth, pictureSize.width),
			y: free(slideHeight, pictureSize.height),
			...pictureSize
		};
	});
	const pictureCoversSlide = $derived(backgroundGap.known && !backgroundGap.x && !backgroundGap.y);

	// Beside a smaller picture the background shows only in strips. As one element it would be drawn
	// across the whole slide on every step of the zoom, so each strip gets a layer of its own.
	const backgroundStrips = $derived.by(() => {
		// One pixel under the picture, so that rounding leaves no gap
		const x = Math.min(slideWidth, Math.ceil(backgroundGap.x) + 1);
		const y = Math.min(slideHeight, Math.ceil(backgroundGap.y) + 1);
		const strips = [];
		if (backgroundGap.x) {
			strips.push({ left: 0, top: 0, width: x, height: slideHeight });
			strips.push({ left: slideWidth - x, top: 0, width: x, height: slideHeight });
		}
		if (backgroundGap.y) {
			strips.push({ left: 0, top: 0, width: slideWidth, height: y });
			strips.push({ left: 0, top: slideHeight - y, width: slideWidth, height: y });
		}
		return strips;
	});

	let hasPerson = $derived((asset[1].people?.filter((x) => x.name).length ?? 0) > 0);
	let zoomIn = $derived(zoomEffect());
	let panDirection = $derived(panEffect());
	const enableZoom = $derived(imageZoom && !isVideo);
	const enablePan = $derived(imagePan && !isVideo);

	const thumbhashUrl = $derived(getThumbhashUrl());

	function getThumbhashUrl() {
		const hash = asset[1].thumbhash;
		if (!hash) return '';
		try {
			return thumbHashToDataURL(decodeBase64(hash));
		} catch {
			return '';
		}
	}

	function GetFace(i: number) {
		const faces = asset[2] as AssetFaceResponseDto[];
		const namedFaces = faces.filter((x) => x.person?.name);
		return namedFaces[i] ?? null;
	}

	function getFaceMetric(
		i: number,
		prop: 'x1' | 'x2' | 'y1' | 'y2' | 'centerX' | 'centerY' | 'width' | 'height'
	): number {
		const face = GetFace(i);
		if (!face) return 0;

		const {
			boundingBoxX1 = 0,
			boundingBoxX2 = 0,
			boundingBoxY1 = 0,
			boundingBoxY2 = 0,
			imageWidth = 1,
			imageHeight = 1
		} = face;

		switch (prop) {
			case 'x1':
				return calcPercent(boundingBoxX1, imageWidth);
			case 'x2':
				return calcPercent(boundingBoxX2, imageWidth);
			case 'y1':
				return calcPercent(boundingBoxY1, imageHeight);
			case 'y2':
				return calcPercent(boundingBoxY2, imageHeight);
			case 'width':
				return calcPercent(boundingBoxX2 - boundingBoxX1, imageWidth);
			case 'height':
				return calcPercent(boundingBoxY2 - boundingBoxY1, imageHeight);
			case 'centerX':
				return calcPercent(boundingBoxX1 + (boundingBoxX2 - boundingBoxX1) / 2, imageWidth);
			case 'centerY':
				return calcPercent(boundingBoxY1 + (boundingBoxY2 - boundingBoxY1) / 2, imageHeight);
		}
	}

	function calcPercent(number1: number, number2: number) {
		return (number1 / number2) * 100;
	}

	function zoomEffect() {
		return 0.5 > Math.random();
	}

	function panEffect() {
		const directions = ['left', 'right', 'up', 'down'];
		return directions[Math.floor(Math.random() * directions.length)];
	}

	const zoomRange = getZoomRange();
	const panRange = getPanRange();
	// The pan goes from half of its distance on one side to half on the other
	const panFrom = `${(panRange.pan * 50).toFixed(2)}%`;
	const panTo = `-${(panRange.pan * 50).toFixed(2)}%`;

	function getScaleValues() {
		if (imageZoom && imagePan) {
			// When both zoom and pan are enabled make sure we have minimum zoom to cover pan offset
			const minScale = panRange.scaleWithZoom;
			const maxScale = minScale + zoomRange.zoomWithPan;
			return {
				startScale: zoomIn ? minScale : maxScale,
				endScale: zoomIn ? maxScale : minScale
			};
		} else if (imageZoom) {
			// Original zoom behavior when only zoom is enabled
			return {
				startScale: zoomIn ? 1 : 1 + zoomRange.zoom,
				endScale: zoomIn ? 1 + zoomRange.zoom : 1
			};
		} else {
			// No zoom but pan give pan slight scale to avoid edges
			const panScale = imagePan ? panRange.scale : 1;
			return {
				startScale: panScale,
				endScale: panScale
			};
		}
	}

	let scaleValues = $derived(getScaleValues());

	export const pause = async () => {
		if (!asset) return;
		if (isVideo && videoElement) {
			videoElement.pause();
		}
	};

	export const play = async () => {
		if (!asset) return;
		if (isVideo && videoElement) {
			try {
				await videoElement.play();
			} catch {
				// Autoplay might be blocked; ignore.
			}
		}
	};
</script>

{#if showInfo}
	<ImageOverlay asset={asset[1]} albums={asset[3]} />
{/if}

<div
	class="immichframe_image relative place-self-center overflow-hidden"
	bind:clientWidth={boxWidth}
	bind:clientHeight={boxHeight}
>
	<!-- Container with zoom-effect -->
	<div
		class="relative w-full h-full {enableZoom ? 'zoom' : ''} {enablePan ? 'pan' : ''}"
		onanimationstart={(event) => {
			if (event.target === event.currentTarget)
				limitSlideFps(event.currentTarget, animationDuration);
		}}
		style="
			--interval: {animationDuration + 2}s;
			--originX: {hasPerson && !isVideo ? getFaceMetric(0, 'centerX') + '%' : 'center'};
			--originY: {hasPerson && !isVideo ? getFaceMetric(0, 'centerY') + '%' : 'center'};
			--start-scale: {scaleValues.startScale};
			--end-scale: {scaleValues.endScale};
			--pan-start-x: {panDirection === 'left' ? panFrom : panDirection === 'right' ? panTo : '0'};
			--pan-end-x: {panDirection === 'left' ? panTo : panDirection === 'right' ? panFrom : '0'};
			--pan-start-y: {panDirection === 'up' ? panFrom : panDirection === 'down' ? panTo : '0'};
			--pan-end-y: {panDirection === 'up' ? panTo : panDirection === 'down' ? panFrom : '0'};"
	>
		{#if debug}
			{#each asset[2]?.map((x) => x.person?.name) ?? [] as _, i}
				<div
					class="face z-900 bg-red-600 absolute"
					style="top: {getFaceMetric(i, 'y1')}%;
						   left: {getFaceMetric(i, 'x1')}%;
						   width: {getFaceMetric(i, 'width')}%;
						   height: {getFaceMetric(i, 'height')}%;"
				></div>
				<div
					class="centerface z-999 w-1 h-1 bg-blue-600 absolute"
					style="top: {getFaceMetric(i, 'centerY')}%;
						   left: {getFaceMetric(i, 'centerX')}%;"
				></div>
			{/each}
		{/if}

		{#if isVideo}
			<!-- Autoplay might be blocked by the browser when playAudio is enabled -->
			<video
				bind:this={videoElement}
				class="{imageFill
					? 'w-screen max-h-screen h-dvh-safe object-cover'
					: 'max-h-screen h-dvh-safe max-w-full object-contain'} w-full h-full"
				src={asset[0]}
				autoplay={!playAudio}
				muted={!playAudio}
				playsinline
				preload="metadata"
				disableRemotePlayback
				poster={thumbhashUrl}
				onloadstart={async (e) => {
					e.currentTarget.currentTime = 0;
					if (playAudio) {
						try {
							await play();
						} catch {
							// Autoplay might be blocked; ignore.
						}
					}
				}}
				onerror={() => {
					console.error('Video failed to load:', asset[0]);
					onAssetError();
				}}
				onloadeddata={({ currentTarget: { videoWidth, videoHeight } }) => {
					pictureRatio = videoWidth / videoHeight;
				}}
				onwaiting={onVideoWaiting}
				onplaying={onVideoPlaying}
			></video>
		{:else}
			<img
				class="{imageFill
					? 'w-screen max-h-screen h-dvh-safe object-cover'
					: 'max-h-screen h-dvh-safe max-w-full object-contain'} w-full h-full"
				src={asset[0]}
				alt="data"
				onload={(e) => {
					const picture = e.currentTarget as HTMLImageElement;
					pictureRatio = picture.naturalWidth / picture.naturalHeight;
				}}
				onerror={() => {
					console.error('Image failed to load:', asset[0]);
					onAssetError();
				}}
			/>
		{/if}
	</div>
</div>
<AssetInfo
	asset={asset[1]}
	albums={asset[3]}
	{showLocation}
	{showPhotoDate}
	{showImageDesc}
	{showPeopleDesc}
	{showTagsDesc}
	{showAlbumName}
	{split}
/>
{#if thumbhashUrl}
	<img
		class="absolute flex w-full h-full z-[-1]"
		class:invisible={pictureCoversSlide || backgroundStrips.length > 0}
		src={thumbhashUrl}
		alt="data"
		bind:clientWidth={slideWidth}
		bind:clientHeight={slideHeight}
	/>
	{#each backgroundStrips as { left, top, width, height }, i (i)}
		<!-- The whole picture, cut to the strip: a CSS background would fade out at the cut -->
		<div
			class="background-strip absolute overflow-hidden z-[-1]"
			style="left: {left}px; top: {top}px; width: {width}px; height: {height}px"
		>
			<img
				class="absolute max-w-none"
				style="left: {-left}px; top: {-top}px; width: {slideWidth}px; height: {slideHeight}px"
				src={thumbhashUrl}
				alt=""
			/>
		</div>
	{/each}
{/if}

<style>
	/* Without this, Chromium can redraw the whole picture on every step of the paused animation */
	.zoom,
	.pan {
		will-change: transform;
	}

	.zoom {
		animation: zoom var(--interval) ease-out forwards;
		transform-origin: var(--originX, center) var(--originY, center);
	}

	.pan {
		animation: pan var(--interval) ease-in-out forwards;
	}

	.zoom.pan {
		animation: zoom-pan var(--interval) ease-in-out forwards;
		transform-origin: var(--originX, center) var(--originY, center);
	}

	@keyframes zoom {
		from {
			transform: scale(var(--start-scale, 1));
		}
		to {
			transform: scale(var(--end-scale, 1.3));
		}
	}

	@keyframes pan {
		from {
			transform: translateX(var(--pan-start-x, 0)) translateY(var(--pan-start-y, 0))
				scale(var(--start-scale, 1));
		}
		to {
			transform: translateX(var(--pan-end-x, 0)) translateY(var(--pan-end-y, 0))
				scale(var(--end-scale, 1));
		}
	}

	@keyframes zoom-pan {
		from {
			transform: translateX(var(--pan-start-x, 0)) translateY(var(--pan-start-y, 0))
				scale(var(--start-scale, 1));
		}
		to {
			transform: translateX(var(--pan-end-x, 0)) translateY(var(--pan-end-y, 0))
				scale(var(--end-scale, 1.3));
		}
	}

	/* A layer of its own: otherwise it is drawn as part of the whole slide, see backgroundStrips */
	.background-strip {
		will-change: transform;
	}
</style>
