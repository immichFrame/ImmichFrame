import { writable } from 'svelte/store';

/** Size of the clock panel in pixels, for the blurred picture behind it */
export const clockSizeStore = writable({ width: 0, height: 0 });
