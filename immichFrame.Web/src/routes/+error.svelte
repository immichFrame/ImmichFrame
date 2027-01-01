<script lang="ts">
	import { onMount } from 'svelte';
	import { page } from '$app/state';
	import ErrorElement from '$lib/components/elements/error-element.svelte';

	const RELOAD_ON_ERROR_MS = 30000;

	// The server may still be starting. Try again, as the slideshow does when it has no photos.
	onMount(() => {
		if (page.status < 500) return;
		const reload = window.setTimeout(() => window.location.reload(), RELOAD_ON_ERROR_MS);
		return () => window.clearTimeout(reload);
	});
</script>

{#if page.status >= 500}
	<ErrorElement />
{:else}
	<h1>{page.status}</h1>
	<p>{page.error?.message}</p>
{/if}
