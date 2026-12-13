using UnityEngine;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// 本地平面投影，與 DataPipeline/common.py 完全一致（查證來源：DataPipeline/README.md
    /// 「座標投影」與 manifest metadata.projection.formula）：
    /// 原點高雄車站附近 (22.6399, 120.3021)，R=6378137，
    /// x = R*cos(原點緯度)*rad(lon-原點經度)，z = R*rad(lat-原點緯度)，單位公尺。
    /// 資料檔內的 x/z 已是投影後座標，執行時多半直接使用；本類供經緯度換算與除錯。
    /// </summary>
    public static class GeoProjection
    {
        public const double OriginLat = 22.6399;
        public const double OriginLon = 120.3021;
        const double EarthRadius = 6378137.0;

        public static Vector3 ToWorld(double lat, double lon, float y = 0f)
        {
            double x = EarthRadius * System.Math.Cos(OriginLat * System.Math.PI / 180.0)
                       * (lon - OriginLon) * System.Math.PI / 180.0;
            double z = EarthRadius * (lat - OriginLat) * System.Math.PI / 180.0;
            return new Vector3((float)x, y, (float)z);
        }

        public static void ToGeo(Vector3 w, out double lat, out double lon)
        {
            lat = OriginLat + (w.z / EarthRadius) * 180.0 / System.Math.PI;
            lon = OriginLon + (w.x / (EarthRadius * System.Math.Cos(OriginLat * System.Math.PI / 180.0)))
                  * 180.0 / System.Math.PI;
        }
    }
}
