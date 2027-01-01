import tailwindcss from '@tailwindcss/postcss';
import unregisterOptionalVars from './postcss-unregister-optional-vars.js';
import unwrapLayers from './postcss-unwrap-layers.js';

export default {
	plugins: [tailwindcss(), unwrapLayers(), unregisterOptionalVars()]
};
