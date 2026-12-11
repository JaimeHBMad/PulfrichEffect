using UnityEngine;

// La pelota va de A a B y vuelve, sin parar.
// A y B son dos objetos vacíos que colocas tú en la escena.
public class PelotaAmes : MonoBehaviour
{
    public Transform puntoA;
    public Transform puntoB;
    public float segundosPorPasada = 4f;   // lo que tarda en ir de A a B

    void Update()
    {
        if (!puntoA || !puntoB) return;
        float t = Mathf.PingPong(Time.time / segundosPorPasada, 1f);
        transform.position = Vector3.Lerp(puntoA.position, puntoB.position, t);
    }
}
