/**
 * ImmichFrame.WebApi
 * 1.0
 * DO NOT MODIFY - This file has been generated using oazapfts.
 * See https://www.npmjs.com/package/oazapfts
 */
import * as Oazapfts from "@oazapfts/runtime";
import * as QS from "@oazapfts/runtime/query";
export const defaults: Oazapfts.Defaults<Oazapfts.CustomHeaders> = {
    headers: {},
    baseUrl: "/"
};
const oazapfts = Oazapfts.runtime(defaults);
export const servers = {};
export type AdminStatusDto = {
    state?: AdminUiState;
};
export type AdminSetupDto = {
    adminPassword?: string | null;
};
export type SettingsUpdateResultDto = {
    warnings?: string[] | null;
};
export type ProblemDetails = {
    "type"?: string | null;
    title?: string | null;
    status?: number | null;
    detail?: string | null;
    instance?: string | null;
    [key: string]: any;
};
export type WeatherCity = {
    id?: number;
    name?: string | null;
    country?: string | null;
    latitude?: number;
    longitude?: number;
};
export type GeneralSettings = {
    downloadImages?: boolean;
    language?: string | null;
    imageLocationFormat?: string | null;
    photoDateFormat?: string | null;
    interval?: number;
    transitionDuration?: number;
    showClock?: boolean;
    clockFormat?: string | null;
    clockDateFormat?: string | null;
    showProgressBar?: boolean;
    showPhotoDate?: boolean;
    showImageDesc?: boolean;
    showPeopleDesc?: boolean;
    showTagsDesc?: boolean;
    showAlbumName?: boolean;
    showImageLocation?: boolean;
    primaryColor?: string | null;
    secondaryColor?: string | null;
    style?: string | null;
    baseFontSize?: string | null;
    showWeatherDescription?: boolean;
    weatherIconUrl?: string | null;
    imageZoom?: boolean;
    imagePan?: boolean;
    imageFill?: boolean;
    playAudio?: boolean;
    layout?: string | null;
    renewImagesDuration?: number;
    webcalendars?: string[] | null;
    refreshAlbumPeopleInterval?: number;
    weatherApiKey?: string | null;
    unitSystem?: string | null;
    weatherLatLong?: string | null;
    weatherCityId?: number | null;
    weatherLocation?: WeatherCity;
    webhook?: string | null;
    authenticationSecret?: string | null;
    adminPassword?: string | null;
};
export type ServerAccountSettings = {
    immichServerUrl?: string | null;
    apiKey?: string | null;
    apiKeyFile?: string | null;
    showMemories?: boolean;
    showOnThisDayMemories?: boolean;
    showBirthdayMemories?: boolean;
    showFavorites?: boolean;
    showArchived?: boolean;
    showVideos?: boolean;
    imagesFromDays?: number | null;
    imagesFromDate?: string | null;
    imagesUntilDate?: string | null;
    albums?: string[] | null;
    excludedAlbums?: string[] | null;
    people?: string[] | null;
    tags?: string[] | null;
    rating?: number | null;
};
export type ServerSettings = {
    General?: GeneralSettings;
    Accounts?: ServerAccountSettings[] | null;
};
export type AccountTestResultDto = {
    success?: boolean;
    message?: string | null;
    version?: string | null;
};
export type ExifResponseDto = {
    city?: string | null;
    state?: string | null;
    country?: string | null;
    dateTimeOriginal?: string | null;
    description?: string | null;
    exifImageWidth?: number | null;
    exifImageHeight?: number | null;
    orientation?: string | null;
    fileSizeInByte?: number | null;
    make?: string | null;
    model?: string | null;
    fNumber?: number | null;
    exposureTime?: string | null;
    focalLength?: number | null;
    iso?: number | null;
    rating?: number | null;
};
export type PersonResponseDto = {
    id: string;
    name: string;
    birthDate?: string | null;
};
export type TagResponseDto = {
    id: string;
    name: string;
    value: string;
};
export type AssetResponseDto = {
    id: string;
    "type": AssetTypeEnum;
    originalFileName: string;
    localDateTime: string;
    duration?: number | null;
    thumbhash?: string | null;
    exifInfo?: ExifResponseDto;
    people?: PersonResponseDto[] | null;
    tags?: TagResponseDto[] | null;
    immichServerUrl?: string | null;
};
export type AssetFaceResponseDto = {
    id: string;
    boundingBoxX1: number;
    boundingBoxX2: number;
    boundingBoxY1: number;
    boundingBoxY2: number;
    imageWidth: number;
    imageHeight: number;
    person?: PersonResponseDto;
};
export type AlbumResponseDto = {
    id: string;
    albumName: string;
};
export type ImageResponse = {
    randomImageBase64: string | null;
    thumbHashImageBase64: string | null;
    photoDate: string | null;
    imageLocation: string | null;
};
export type IAppointment = {
    startTime?: string;
    duration?: string;
    endTime?: string;
    summary?: string | null;
    description?: string | null;
    location?: string | null;
};
export type ClientSettingsDto = {
    interval?: number;
    transitionDuration?: number;
    downloadImages?: boolean;
    renewImagesDuration?: number;
    showClock?: boolean;
    clockFormat?: string | null;
    clockDateFormat?: string | null;
    showPhotoDate?: boolean;
    showProgressBar?: boolean;
    photoDateFormat?: string | null;
    showImageDesc?: boolean;
    showPeopleDesc?: boolean;
    showTagsDesc?: boolean;
    showAlbumName?: boolean;
    showImageLocation?: boolean;
    imageLocationFormat?: string | null;
    primaryColor?: string | null;
    secondaryColor?: string | null;
    style?: string | null;
    baseFontSize?: string | null;
    showWeatherDescription?: boolean;
    weatherIconUrl?: string | null;
    imageZoom?: boolean;
    imagePan?: boolean;
    imageFill?: boolean;
    playAudio?: boolean;
    layout?: string | null;
    language?: string | null;
};
export type IWeather = {
    location?: string | null;
    temperature?: number;
    unit?: string | null;
    temperatureUnit?: string | null;
    description?: string | null;
    iconId?: string | null;
};
export type WeatherCitySearchRequest = {
    query: string;
    apiKey?: string | null;
};
export function getAdminStatus(opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: AdminStatusDto;
    }>("/api/Admin/Status", {
        ...opts
    });
}
export function setupAdmin(adminSetupDto?: AdminSetupDto, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: SettingsUpdateResultDto;
    } | {
        status: 400;
        data: ProblemDetails;
    } | {
        status: 409;
        data: ProblemDetails;
    }>("/api/Admin/Setup", oazapfts.json({
        ...opts,
        method: "POST",
        body: adminSetupDto
    }));
}
export function getAdminSettings(opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: ServerSettings;
    } | {
        status: 401;
        data: string;
    }>("/api/Admin/Settings", {
        ...opts
    });
}
export function updateAdminSettings(serverSettings?: ServerSettings, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: SettingsUpdateResultDto;
    } | {
        status: 400;
        data: ProblemDetails;
    } | {
        status: 401;
        data: string;
    }>("/api/Admin/Settings", oazapfts.json({
        ...opts,
        method: "PUT",
        body: serverSettings
    }));
}
export function testAccount(serverAccountSettings?: ServerAccountSettings, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: AccountTestResultDto;
    } | {
        status: 401;
        data: string;
    }>("/api/Admin/Settings/TestAccount", oazapfts.json({
        ...opts,
        method: "POST",
        body: serverAccountSettings
    }));
}
export function getAssets({ clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: AssetResponseDto[];
    }>(`/api/Asset${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function getAssetInfo(id: string, { clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: AssetResponseDto;
    }>(`/api/Asset/${encodeURIComponent(id)}/AssetInfo${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function getAssetFaces(id: string, { clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: AssetFaceResponseDto[];
    }>(`/api/Asset/${encodeURIComponent(id)}/AssetFaces${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function getAlbumInfo(id: string, { clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: AlbumResponseDto[];
    }>(`/api/Asset/${encodeURIComponent(id)}/AlbumInfo${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function getImage(id: string, { clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchBlob<{
        status: 200;
        data: Blob;
    }>(`/api/Asset/${encodeURIComponent(id)}/Image${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function getAsset(id: string, { clientIdentifier, assetType }: {
    clientIdentifier?: string;
    assetType?: AssetTypeEnum;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchBlob<{
        status: 200;
        data: Blob;
    } | {
        status: 206;
        data: Blob;
    } | {
        status: 416;
        data: ProblemDetails;
    }>(`/api/Asset/${encodeURIComponent(id)}/Asset${QS.query(QS.explode({
        clientIdentifier,
        assetType
    }))}`, {
        ...opts
    });
}
export function getRandomImageAndInfo({ clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: ImageResponse;
    }>(`/api/Asset/RandomImageAndInfo${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function getAppointments({ clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: IAppointment[];
    }>(`/api/Calendar${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function getConfig({ clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: ClientSettingsDto;
    }>(`/api/Config${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function getVersion(opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: string;
    }>("/api/Config/Version", {
        ...opts
    });
}
export function getWeather({ clientIdentifier }: {
    clientIdentifier?: string;
} = {}, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: IWeather;
    }>(`/api/Weather${QS.query(QS.explode({
        clientIdentifier
    }))}`, {
        ...opts
    });
}
export function searchWeatherCities(weatherCitySearchRequest?: WeatherCitySearchRequest, opts?: Oazapfts.RequestOpts) {
    return oazapfts.fetchJson<{
        status: 200;
        data: WeatherCity[];
    } | {
        status: 400;
        data: ProblemDetails;
    } | {
        status: 401;
        data: string;
    } | {
        status: 502;
        data: ProblemDetails;
    }>("/api/Admin/Weather/SearchCities", oazapfts.json({
        ...opts,
        method: "POST",
        body: weatherCitySearchRequest
    }));
}
export const AdminUiState = {
    Setup: "setup",
    Login: "login",
    Disabled: "disabled",
    File: "file"
} as const;
export type AdminUiState = (typeof AdminUiState)[keyof typeof AdminUiState];
export const AssetTypeEnum = {
    Image: "image",
    Video: "video",
    Audio: "audio",
    Other: "other"
} as const;
export type AssetTypeEnum = (typeof AssetTypeEnum)[keyof typeof AssetTypeEnum];
