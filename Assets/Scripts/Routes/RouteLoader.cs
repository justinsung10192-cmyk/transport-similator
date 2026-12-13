using System;
using System.Collections;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.Routes
{
    /// <summary>路線檔載入（StreamingAssets/Data/Routes/*.json，Android 用 UnityWebRequest）。</summary>
    public static class RouteLoader
    {
        public static IEnumerator LoadRoute(string fileName,
            Action<RouteDefinition> onOk, Action<string> onError)
        {
            string json = null;
            string error = null;
            yield return StreamingData.LoadText("Data/Routes/" + fileName,
                text => json = text,
                err => error = err);
            if (json == null)
            {
                if (onError != null) onError(error ?? fileName);
                yield break;
            }
            RouteDefinition route = null;
            try
            {
                route = RouteParser.Parse(json);
            }
            catch (Exception e)
            {
                Debug.LogError("[Routes] " + fileName + " 解析失敗: " + e.Message);
            }
            if (route == null)
            {
                if (onError != null) onError(fileName + " parse failed");
                yield break;
            }
            foreach (RouteDirection d in route.Directions)
                Debug.Log("[Routes] " + route.Name + " " + d.Key + ": " + d.Stops.Count
                          + " 站, path " + d.Path.Count + " 點 / "
                          + Mathf.RoundToInt(d.PathLength) + "m");
            if (onOk != null) onOk(route);
        }
    }
}
