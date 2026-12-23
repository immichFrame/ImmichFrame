import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import postcss from 'postcss';
import config from './postcss.config.js';

test('oklch() variables have an rgb() fallback for browsers that cannot parse them', async () => {
	const from = fileURLToPath(new URL('./src/app.css', import.meta.url));
	const { root } = await postcss(config.plugins).process(await readFile(from, 'utf8'), { from });

	const values = [];
	const unguarded = [];
	root.walkDecls((decl) => {
		if (decl.prop === '--color-gray-400') values.push(decl.value);
		if (!decl.variable || !decl.value.includes('oklch(')) return;

		let parent = decl.parent;
		while (parent && parent.name !== 'supports') parent = parent.parent;
		if (!parent) unguarded.push(`${decl.prop}: ${decl.value}`);
	});

	assert.deepEqual(unguarded, []);
	// The error view's text colour: rgb() first, the original kept for newer browsers.
	assert.deepEqual(values, ['rgb(153, 161, 175)', 'oklch(70.7% 0.022 261.325)']);
});
