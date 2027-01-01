<script lang="ts">
	import * as api from '$lib/index';
	import { onMount } from 'svelte';
	import { format } from 'date-fns';
	import * as locale from 'date-fns/locale';
	import { configStore } from '$lib/stores/config.store';
	import { clientIdentifierStore } from '$lib/stores/persist.store';

	api.init();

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
		let clockTimer: number;
		// "s", "S", "t", "T" and the localized "pp" show seconds; quoted text doesn't count
		const showsSeconds = [
			$configStore.clockFormat ?? 'HH:mm:ss',
			$configStore.clockDateFormat ?? ''
		]
			.map((pattern) => pattern.replace(/'[^']*'/g, ''))
			.some((pattern) => /[sStT]|pp/.test(pattern));
		const unit = showsSeconds ? 1000 : 60_000;
		const updateClock = () => {
			now = new Date();
			// Wake up when the shown time changes, but at least every 10 seconds in case the
			// system clock gets corrected.
			clockTimer = window.setTimeout(updateClock, Math.min(unit - (now.getTime() % unit), 10_000));
		};
		updateClock();

		getWeather();
		const weatherInterval = setInterval(() => getWeather(), 10 * 60 * 1000);

		return () => {
			clearTimeout(clockTimer);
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
	{$configStore.style == 'transition' ? 'bg-linear-to-r from-frame-secondary from-0% pr-10' : ''}
	{$configStore.style == 'blur' ? 'backdrop-blur-lg rounded-tr-2xl' : ''}	
	drop-shadow-2xl p-3"
>
	<p id="clockdate" class="mt-2 text-sm sm:text-sm md:text-md lg:text-xl font-thin text-shadow-sm">
		{formattedDate()}
	</p>
	<p
		id="clocktime"
		class="mt-2 text-4xl sm:text-4xl md:text-6xl lg:text-8xl font-bold text-shadow-lg tabular-nums"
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
