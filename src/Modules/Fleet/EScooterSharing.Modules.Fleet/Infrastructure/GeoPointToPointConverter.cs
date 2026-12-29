using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

/// <summary>
/// NetTopologySuite'i domain'den uzak tutar: domain <see cref="GeoPoint"/> konuşur, veritabanı sütunu ise PostGIS
/// <c>geometry(Point,4326)</c> tipindedir.
/// </summary>
/// <remarks>
/// NetTopologySuite (NTS), geometriler (nokta, çizgi, poligon) için .NET kütüphanesidir; Npgsql eklentisi bu
/// tipleri PostGIS sütunlarına eşler. Eksen sırasına dikkat: NTS ve PostGIS <c>X = boylam, Y = enlem</c> kullanır,
/// insanların koordinat söyleme sırasının tersi. SRID 4326, GPS koordinat sistemi WGS84'ün kimlik numarasıdır.
/// </remarks>
internal sealed class GeoPointToPointConverter() : ValueConverter<GeoPoint, Point>(
    point => ToPoint(point),
    geometry => new GeoPoint(geometry.Y, geometry.X))
{
    public const int Wgs84Srid = 4326;

    public const string ColumnType = "geometry(Point,4326)";

    private static readonly GeometryFactory Factory = NtsGeometryServices.Instance.CreateGeometryFactory(Wgs84Srid);

    public static Point ToPoint(GeoPoint point) => Factory.CreatePoint(new Coordinate(point.Lon, point.Lat));
}
