<script lang="ts">
	import * as api from '$lib/index';
	import { onDestroy, onMount } from 'svelte';
	import { format } from 'date-fns';
	import * as locale from 'date-fns/locale';
	import { clockSizeStore } from '$lib/stores/clock-size.store';
	import { configStore } from '$lib/stores/config.store';
	import { clientIdentifierStore } from '$lib/stores/persist.store';

	api.init();

	let width = $state(0);
	let height = $state(0);
	$effect(() => clockSizeStore.set({ width, height }));
	onDestroy(() => clockSizeStore.set({ width: 0, height: 0 }));

	let weather = $state<api.IWeather | null>(null);

	const localeToUse = $derived(
		() => locale[$configStore.language as keyof typeof locale] ?? locale.enUS
	);

	let now = $state(new Date());

	const formattedDate = $derived(() =>
		format(now, $configStore.clockDateFormat ?? 'eee, MMM d', {
			locale: localeToUse()
		})
	);

	const timePortion = $derived(() => format(now, $configStore.clockFormat ?? 'HH:mm:ss'));

	const primaryIconId = $derived(() => {
        if (!weather?.iconId) return null;
        const firstId = weather.iconId.split(',')[0].trim();
        return firstId || null;
    });

	onMount(() => {
		const interval = setInterval(() => {
			now = new Date();
		}, 1000);

		getWeather();
		const weatherInterval = setInterval(() => getWeather(), 10 * 60 * 1000);

		return () => {
			clearInterval(interval);
			clearInterval(weatherInterval);
		};
	});

	async function getWeather() {
		try {
			const weatherRequest = await api.getWeather({ clientIdentifier: $clientIdentifierStore });
			if (weatherRequest.status === 200) {
				weather = weatherRequest.data;
			} else {
				console.warn('Unexpected weather status:', weatherRequest.status);
			}
		} catch (err) {
			console.error('Error fetching weather:', err);
		}
	}
</script>

<div
	id="clock"
	class="fixed bottom-0 left-0 z-10 text-center text-frame-primary
	{$configStore.style == 'solid' ? 'bg-frame-secondary rounded-tr-2xl' : ''}
	{$configStore.style == 'blur' ? 'backdrop-blur-lg rounded-tr-2xl' : ''}
	{$configStore.style == 'transition' ? 'bg-linear-to-r from-frame-secondary from-0% pr-10' : ''}
	drop-shadow-2xl p-3"
	bind:offsetWidth={width}
	bind:offsetHeight={height}
>
	<p id="clockdate" class="mt-2 text-sm sm:text-sm md:text-md lg:text-xl font-thin text-shadow-sm">
		{formattedDate()}
	</p>
	<p
		id="clocktime"
		class="mt-2 text-4xl sm:text-4xl md:text-6xl lg:text-8xl font-bold text-shadow-lg"
	>
		{timePortion()}
	</p>
	{#if weather}
    <div id="clockweather">
        <div
            id="clockweatherinfo"
            class="text-xl sm:text-xl md:text-2xl lg:text-3xl font-semibold text-shadow-sm weather-info"
        >
            {#if $configStore.weatherIconUrl && primaryIconId()}
                <img 
                    src="{$configStore.weatherIconUrl.replace('{IconId}', encodeURIComponent(primaryIconId()!))}" 
                    class="icon-weather" 
                    alt="{weather.description}"
                >
            {/if}
            
            <div class="weather-location">{weather.location},</div>
            <div class="weather-temperature">{weather.temperature?.toFixed(1)}°</div>
        </div>
        
        {#if $configStore.showWeatherDescription}
            <p id="clockweatherdesc" class="text-sm sm:text-sm md:text-md lg:text-xl text-shadow-sm">
                {weather.description}
            </p>
        {/if}
    </div>
{/if}
</div>
