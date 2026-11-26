using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class Carrot : NetworkBehaviour
{
    static readonly List<Carrot> All = new List<Carrot>();

    public override void OnNetworkSpawn() { All.Add(this); }
    public override void OnNetworkDespawn() { All.Remove(this); }

    // Nearest carrot within maxDistance meters (height is ignored), or null
    public static Carrot FindNearest(Vector3 from, float maxDistance)
    {
        Carrot best = null;
        float bestDist = maxDistance;
        foreach (var c in All)
        {
            Vector3 d = c.transform.position - from;
            d.y = 0;
            if (d.magnitude <= bestDist) { best = c; bestDist = d.magnitude; }
        }
        return best;
    }
}