/** Object URLs of pictures that may have transparent parts */
export const transparentPictures = new Set<string>();

/**
 * Whether a picture file can have transparent pixels. Only the file header is read: JPEG never
 * has them, WebP says so in its first chunk. Anything else counts as possibly transparent.
 */
export const mayBeTransparent = async (file: Blob) => {
	if (file.type == 'image/jpeg') return false;
	if (file.type != 'image/webp') return true;
	const bytes = new Uint8Array(await file.slice(0, 25).arrayBuffer());
	if (bytes.length < 25) return true;
	const chunk = String.fromCharCode(bytes[12], bytes[13], bytes[14], bytes[15]);
	// Lossy without an alpha chunk
	if (chunk == 'VP8 ') return false;
	// Extended format: alpha flag. Lossless: the alpha_is_used bit after the two 14-bit sizes.
	if (chunk == 'VP8X') return (bytes[20] & 0x10) != 0;
	if (chunk == 'VP8L') return (bytes[24] & 0x10) != 0;
	return true;
};
