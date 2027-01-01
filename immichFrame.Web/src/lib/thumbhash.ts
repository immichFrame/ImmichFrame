import type { AssetResponseDto } from '$lib/immichFrameApi';
import { decodeBase64 } from '$lib/utils';
import { thumbHashToDataURL } from 'thumbhash';

export const getThumbhashUrl = (asset: AssetResponseDto) => {
	if (!asset.thumbhash) return '';
	try {
		return thumbHashToDataURL(decodeBase64(asset.thumbhash));
	} catch {
		return '';
	}
};
