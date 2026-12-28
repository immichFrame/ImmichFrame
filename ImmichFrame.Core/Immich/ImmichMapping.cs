using ImmichFrame.Core.Exceptions;
using ImmichFrame.Core.Models;
using Api = ImmichFrame.Core.Immich.Client.Models;

namespace ImmichFrame.Core.Immich;

/// <summary>
/// Maps the generated Immich models to ImmichFrame's own models. When Immich changes its API, this is
/// the one place that has to follow.
/// </summary>
internal static class ImmichMapping
{
    public static ImmichServerVersion ToModel(this Api.ServerVersionResponseDto version) => new(
        Require(version.Major, "server version major"),
        Require(version.Minor, "server version minor"),
        Require(version.Patch, "server version patch"),
        version.Prerelease);

    public static AssetResponseDto ToModel(this Api.AssetResponseDto asset) => new()
    {
        Id = Require(asset.Id, "asset id"),
        Type = asset.Type switch
        {
            Api.AssetTypeEnum.IMAGE => AssetTypeEnum.Image,
            Api.AssetTypeEnum.VIDEO => AssetTypeEnum.Video,
            Api.AssetTypeEnum.AUDIO => AssetTypeEnum.Audio,
            _ => AssetTypeEnum.Other
        },
        OriginalFileName = asset.OriginalFileName ?? string.Empty,
        LocalDateTime = asset.LocalDateTime ?? default,
        Duration = asset.Duration,
        Thumbhash = asset.Thumbhash,
        ExifInfo = asset.ExifInfo?.ToModel(),
        People = asset.People?.Select(p => p.ToModel()).ToList(),
        Tags = asset.Tags?.Select(t => t.ToModel()).ToList()
    };

    public static ExifResponseDto ToModel(this Api.ExifResponseDto exif) => new()
    {
        City = exif.City,
        State = exif.State,
        Country = exif.Country,
        DateTimeOriginal = exif.DateTimeOriginal,
        TimeZone = exif.TimeZone,
        Description = exif.Description,
        ExifImageWidth = exif.ExifImageWidth,
        ExifImageHeight = exif.ExifImageHeight,
        Orientation = exif.Orientation,
        FileSizeInByte = exif.FileSizeInByte,
        Make = exif.Make,
        Model = exif.Model,
        FNumber = exif.FNumber,
        ExposureTime = exif.ExposureTime,
        FocalLength = exif.FocalLength,
        Iso = exif.Iso,
        Rating = exif.Rating
    };

    public static PersonResponseDto ToModel(this Api.PersonResponseDto person) => new()
    {
        Id = Require(person.Id, "person id"),
        Name = person.Name ?? string.Empty,
        BirthDate = person.BirthDate is { } birthDate
            ? new DateOnly(birthDate.Year, birthDate.Month, birthDate.Day)
            : null
    };

    public static TagResponseDto ToModel(this Api.TagResponseDto tag) => new()
    {
        Id = Require(tag.Id, "tag id"),
        Name = tag.Name ?? string.Empty,
        Value = tag.Value ?? string.Empty
    };

    public static AssetFaceResponseDto ToModel(this Api.AssetFaceResponseDto face) => new()
    {
        Id = Require(face.Id, "face id"),
        BoundingBoxX1 = face.BoundingBoxX1 ?? 0,
        BoundingBoxX2 = face.BoundingBoxX2 ?? 0,
        BoundingBoxY1 = face.BoundingBoxY1 ?? 0,
        BoundingBoxY2 = face.BoundingBoxY2 ?? 0,
        ImageWidth = face.ImageWidth ?? 0,
        ImageHeight = face.ImageHeight ?? 0,
        Person = face.Person?.ToModel()
    };

    public static AlbumResponseDto ToModel(this Api.AlbumResponseDto album) => new()
    {
        Id = Require(album.Id, "album id"),
        AlbumName = album.AlbumName ?? string.Empty
    };

    public static ImmichMemory ToModel(this Api.MemoryResponseDto memory) => new(
        memory.Type,
        memory.Data?.Year,
        memory.Assets?.Select(a => a.ToModel()).ToList() ?? []);

    private static T Require<T>(T? value, string field) where T : struct
        => value ?? throw new ImmichFrameException($"Immich sent a response without {field}.");
}
