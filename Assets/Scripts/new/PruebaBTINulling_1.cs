using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Prueba BTI por anulación (nulling) con el tren de barras (MovementBarsNew3).
/// Cada ensayo empieza con un desfase entre ojos y el participante lo corrige con saltos a izquierda/derecha
/// (grandes y pequeños) hasta que deja de ver las barras en profundidad, y entonces confirma.
/// Condiciones: densidades ópticas × desfases iniciales, cada combinación X veces y en orden aleatorio.
/// Cada ensayo se guarda en un CSV en Resultados/BTI/<participante>/.
///
/// MONTAJE: una o varias PAREJAS de quads. Cada pareja = el quad del ojo izquierdo y su gemelo del derecho
/// (misma posición, rotación, escala, seed, nº de barras y velocidad). Ej.: LinesL/Quad (1) + LinesR/Quad (1).
/// El mismo desfase se aplica a todas las parejas. Ponlo en un objeto distinto de las barras.
///
/// ENTRADAS: igual que con las pelotas, PlayerInput (Behavior = Invoke Unity Events). En sus eventos se enlazan
/// SaltoIzquierdaGrande, SaltoDerechaGrande, SaltoIzquierdaPequeno, SaltoDerechaPequeno, Confirmar
/// y, si no se empieza al arrancar, IniciarPruebaInput.
///
/// SIGNO: el desfase equivale a un retraso temporal de un ojo: retraso = desfase / |velocidad| (s).
/// Positivo = ojo izquierdo retrasado, negativo = ojo derecho retrasado, EN TODAS LAS PAREJAS: a cada pareja
/// se le aplica en el sentido en que se mueve su textura, así que da igual que unas vayan a +0.1 y otras a -0.1,
/// o que el quad esté girado. Es lo mismo que hace el filtro: retrasa el mismo ojo en todas las bandas.
/// </summary>
public class PruebaBTINulling_1 : MonoBehaviour
{
    [Serializable]
    public class ParBarras
    {
        [Tooltip("Quad con Ojo = Izquierdo.")]
        public MovementBarsNew3 izquierdo;
        [Tooltip("Su gemelo con Ojo = Derecho.")]
        public MovementBarsNew3 derecho;
    }

    [Header("Referencias")]
    [Tooltip("Filtro VDF. Opcional: si se deja vacío no se aplica ninguna densidad óptica (solo se apunta en el CSV).")]
    public PulfrichControllerNew Filtro;
    [Tooltip("Parejas de quads (izquierdo + derecho). Todas reciben el mismo desfase.")]
    public ParBarras[] pares;

    [Header("Condiciones")]
    [Tooltip("Densidades ópticas CON SIGNO. Negativa = filtro en ojo izquierdo, positiva = ojo derecho, 0 = sin filtro.")]
    public float[] densidadesOpticas = { -0.2f, 0f, 0.2f };

    [Tooltip("Desfase entre ojos con el que empieza cada ensayo, en proporción de la textura (UV). Positivo = ojo izquierdo retrasado, negativo = ojo derecho retrasado.")]
    public float[] desfasesIniciales = { -0.002f, 0.002f };    // con speed = 0.1 equivalen a ±20 ms. Empezar por los dos lados compensa la tendencia a quedarse corto

    [Tooltip("Variación aleatoria (±) que se suma al desfase inicial para que no se puedan contar las pulsaciones. 0 = sin variación.")]
    public float variacionInicial = 0f;

    public int repeticiones = 5;                                // veces que se repite cada combinación

    [SerializeField] private int totalEnsayos;                  // solo informativo: densidades * desfases iniciales * repeticiones

    [Header("Ajuste del participante")]
    [Tooltip("Cuánto cambia el desfase con un salto grande (UV).")]
    public float pasoGrande = 0.0005f;                          // con speed = 0.1 → 5 ms
    [Tooltip("Cuánto cambia el desfase con un salto pequeño (UV).")]
    public float pasoPequeno = 0.0001f;                         // con speed = 0.1 → 1 ms
    [Tooltip("Valor máximo (en valor absoluto) que puede alcanzar el desfase (UV).")]
    public float limiteDesfase = 0.01f;

    public enum OjosQueSeMueven { Ambos, SoloIzquierdo, SoloDerecho }
    [Tooltip("Ambos = medio desfase a cada ojo (las barras no se desplazan de lado al ajustar). SoloIzquierdo / SoloDerecho = todo el desfase en las barras de ese ojo, como con los saltos de antes. El resultado (desfase entre ojos) es el mismo.")]
    public OjosQueSeMueven ojosQueSeMueven = OjosQueSeMueven.Ambos;

    [Header("Desarrollo")]
    public bool aleatorizarOrden = true;
    public bool empezarAlArrancar = true;

    [Tooltip("Cada ensayo empieza con las barras en una posición al azar, para que la posición de las barras no sirva de pista.")]
    public bool faseInicialAleatoria = true;

    [Tooltip("Segundos con las barras ocultas entre ensayos.")]
    public float pausaEntreEnsayos = 1f;

    [Header("Registro")]
    public string idParticipante = "P01";           // nombre de la carpeta y del CSV

    [Header("Sonidos")]
    [Tooltip("Suena al confirmar. Vacío = sin sonido.")]
    public AudioClip sonidoConfirmar;
    [Tooltip("Suena al terminar la prueba. Vacío = sin sonido.")]
    public AudioClip sonidoFin;

    [Range(0f, 1f)] public float volumenSonidos = 1f;
    [Tooltip("Opcional. Si se deja vacío, se usa el AudioSource de este objeto o se crea uno 2D.")]
    public AudioSource fuenteAudio;

    private struct Ensayo { public float densidad; public float inicio; }

    private readonly List<Ensayo> ensayos = new List<Ensayo>();
    private bool enCurso;
    private bool ajustando;             // true solo mientras el participante puede ajustar y confirmar
    private bool confirmado;
    private double desfaseActual;       // double para no arrastrar error de coma flotante al sumar muchos pasos
    private int numAjustes;             // pulsaciones de ajuste en el ensayo (las que chocan con el límite no cuentan)
    private string rutaCsv;

    void OnValidate()
    {
        if (densidadesOpticas == null || desfasesIniciales == null) return;
        totalEnsayos = densidadesOpticas.Length * desfasesIniciales.Length * repeticiones;
    }

    void Awake()
    {
        if (fuenteAudio == null)
        {
            fuenteAudio = GetComponent<AudioSource>();
            if (fuenteAudio == null)
            {
                fuenteAudio = gameObject.AddComponent<AudioSource>();
                fuenteAudio.playOnAwake = false;
                fuenteAudio.spatialBlend = 0f;      // 2D
            }
        }
    }

    void Start()
    {
        if (empezarAlArrancar) IniciarPrueba();
    }

    public void IniciarPrueba()
    {
        if (enCurso)                            // la comprobación va ANTES de arrancar la corrutina
        {
            Debug.LogWarning("La prueba BTI ya está en curso.");
            return;
        }
        StartCoroutine(EjecutarPrueba());
    }

    // ---------- Input (PlayerInput → Invoke Unity Events) ----------
    // Cada acción tipo Button se enlaza en los eventos del PlayerInput a una de estas funciones.
    // PlayerInput llama a la función al empezar, al hacerse y al soltar la acción; solo se usa "performed"
    // para que cada pulsación cuente una vez. Fuera de un ensayo (o en la pausa) se ignoran.

    // Izquierda = baja el desfase (retrasa más el ojo derecho)
    public void SaltoIzquierdaGrande(InputAction.CallbackContext ctx)
    {
        if (ctx.performed) Ajustar(-pasoGrande);
    }

    // Derecha = sube el desfase (retrasa más el ojo izquierdo)
    public void SaltoDerechaGrande(InputAction.CallbackContext ctx)
    {
        if (ctx.performed) Ajustar(+pasoGrande);
    }

    public void SaltoIzquierdaPequeno(InputAction.CallbackContext ctx)
    {
        if (ctx.performed) Ajustar(-pasoPequeno);
    }

    public void SaltoDerechaPequeno(InputAction.CallbackContext ctx)
    {
        if (ctx.performed) Ajustar(+pasoPequeno);
    }

    // Da por bueno el ajuste y pasa al siguiente ensayo
    public void Confirmar(InputAction.CallbackContext ctx)
    {
        if (!ctx.performed || !ajustando) return;
        ajustando = false;
        confirmado = true;
    }

    public void IniciarPruebaInput(InputAction.CallbackContext ctx)     // por si no se quiere empezar al arrancar
    {
        if (ctx.performed) IniciarPrueba();
    }

    private void Ajustar(float paso)
    {
        if (!ajustando) return;

        double nuevo = Math.Max(-limiteDesfase, Math.Min(limiteDesfase, desfaseActual + paso));
        if (nuevo == desfaseActual) return;     // ya estaba en el límite

        // Solo se aplica la diferencia, así las barras siguen moviéndose sin saltos de fase
        float deltaUV = (float)(DesfaseUV(nuevo) - DesfaseUV(desfaseActual));

        // En MovementBarsNew3 Saltar(+x) resta x al offset. Izquierdo +offset, derecho -offset (según el reparto),
        // y en el sentido en que se mueve cada pareja para que sea el mismo retraso en todas
        foreach (ParBarras p in pares)
        {
            float d = deltaUV * Sentido(p);
            p.izquierdo.Saltar(-d * PesoIzquierdo);
            p.derecho.Saltar(d * PesoDerecho);
        }

        desfaseActual = nuevo;
        numAjustes++;
        Debug.Log($"Desfase: {desfaseActual:F6}");
    }

    // ---------- Desarrollo de la prueba ----------

    private IEnumerator EjecutarPrueba()
    {
        enCurso = true;

        yield return null;      // un frame para que las barras hayan generado su textura

        if (!ComprobarMontaje())
        {
            enCurso = false;
            yield break;
        }

        GenerarEnsayos();
        if (ensayos.Count == 0)
        {
            Debug.LogError("PruebaBTINulling: no hay ensayos. Pon al menos una densidad óptica y un desfase inicial.");
            enCurso = false;
            yield break;
        }

        CrearCsv();

        // Los saltos propios de MovementBarsNew3 se bloquean durante la prueba; se guarda cómo estaban para dejarlos igual
        var teclasPrevias = new List<bool>();
        foreach (ParBarras p in pares)
        {
            teclasPrevias.Add(p.izquierdo.ControlPorTeclas);
            teclasPrevias.Add(p.derecho.ControlPorTeclas);
            p.izquierdo.ControlPorTeclas = false;
            p.derecho.ControlPorTeclas = false;
        }
        if (Filtro != null) Filtro.controlPorTeclado = false;

        Debug.Log($"Prueba BTI iniciada: {ensayos.Count} ensayos. Datos en: {rutaCsv}");

        for (int i = 0; i < ensayos.Count; i++)
        {
            Ensayo e = ensayos[i];

            // Pausa con las barras ocultas; el filtro se cambia al principio para que le dé tiempo a asentarse
            MostrarBarras(false);
            if (Filtro != null) Filtro.AplicarDensidadOptica(e.densidad);   // R +, L -
            if (pausaEntreEnsayos > 0f)
                yield return new WaitForSeconds(pausaEntreEnsayos);

            float variacion = variacionInicial > 0f ? UnityEngine.Random.Range(-variacionInicial, variacionInicial) : 0f;
            desfaseActual = Math.Max(-limiteDesfase, Math.Min(limiteDesfase, (double)e.inicio + variacion));
            double desfaseInicio = desfaseActual;

            AplicarDesfaseInicial(desfaseActual);
            MostrarBarras(true);

            numAjustes = 0;
            confirmado = false;
            ajustando = true;               // a partir de aquí cuentan las pulsaciones
            Debug.Log($"Ensayo {i + 1}/{ensayos.Count} | OD {e.densidad} | desfase inicial {desfaseInicio:F6}");

            float tInicio = Time.time;
            while (!confirmado)             // el participante ajusta hasta que confirma
                yield return null;

            float tiempo = Time.time - tInicio;
            MostrarBarras(false);
            Reproducir(sonidoConfirmar);

            GuardarFila(i + 1, e, desfaseInicio, desfaseActual, numAjustes, tiempo);
        }

        // Fin de la prueba
        MostrarBarras(false);
        if (pausaEntreEnsayos > 0f)
            yield return new WaitForSeconds(pausaEntreEnsayos);    // para que no se solape con el sonido de la última confirmación
        Reproducir(sonidoFin);

        if (Filtro != null)
        {
            Filtro.AplicarDensidadOptica(0f);
            Filtro.controlPorTeclado = true;
        }
        for (int k = 0; k < pares.Length; k++)
        {
            pares[k].izquierdo.ControlPorTeclas = teclasPrevias[2 * k];
            pares[k].derecho.ControlPorTeclas = teclasPrevias[2 * k + 1];
        }

        enCurso = false;
        Debug.Log($"Prueba BTI terminada. Datos guardados en: {rutaCsv}");
    }

    /// <summary>
    /// Pasa un valor de desfase (condiciones, pasos y límite) a UV. Ahora ya están en UV.
    /// Cuando pasen a ser disparidad temporal (ms), la conversión irá solo aquí.
    /// </summary>
    private double DesfaseUV(double valor)
    {
        return valor;
    }

    private void AplicarDesfaseInicial(double desfase)
    {
        float uv = (float)DesfaseUV(desfase);

        foreach (ParBarras p in pares)
        {
            // Cada pareja con su propia posición al azar
            float faseBase = faseInicialAleatoria ? UnityEngine.Random.value : 0f;

            // offset izquierdo - offset derecho = desfase (en el sentido de la pareja).
            // Con offset(t) = offset0 - velocidad*t, eso es que el ojo izquierdo enseña lo que el derecho
            // enseñaba hace desfase/|velocidad| segundos: ojo izquierdo retrasado.
            // Las dos barras de la pareja avanzan igual en su Update, así que el desfase se mantiene mientras no se toque.
            float d = uv * Sentido(p);
            p.izquierdo.ReiniciarCiclo(faseBase + d * PesoIzquierdo);
            p.derecho.ReiniciarCiclo(faseBase - d * PesoDerecho);
        }
    }

    // +1 si la pareja va a velocidad positiva, -1 si va a negativa
    private static float Sentido(ParBarras p) => p.izquierdo.Velocidad < 0f ? -1f : 1f;

    // Parte del desfase que se lleva cada ojo (siempre suman 1)
    private float PesoIzquierdo =>
        ojosQueSeMueven == OjosQueSeMueven.Ambos ? 0.5f : (ojosQueSeMueven == OjosQueSeMueven.SoloIzquierdo ? 1f : 0f);
    private float PesoDerecho => 1f - PesoIzquierdo;

    private void MostrarBarras(bool visible)
    {
        foreach (ParBarras p in pares)
        {
            p.izquierdo.Mostrar(visible);
            p.derecho.Mostrar(visible);
        }
    }

    private bool ComprobarMontaje()
    {
        if (pares == null || pares.Length == 0)
        {
            Debug.LogError("PruebaBTINulling: añade al menos una pareja de quads (izquierdo + derecho).");
            return false;
        }
        for (int k = 0; k < pares.Length; k++)
        {
            ParBarras p = pares[k];
            if (p == null || p.izquierdo == null || p.derecho == null)
            {
                Debug.LogError($"PruebaBTINulling: a la pareja {k} le falta algún quad.");
                return false;
            }
            if (p.izquierdo == p.derecho)
            {
                Debug.LogError($"PruebaBTINulling: en la pareja {k} el izquierdo y el derecho son el mismo objeto.");
                return false;
            }
        }
        // Avisos: la prueba sigue, pero conviene revisarlo
        if (FindAnyObjectByType<PlayerInput>() == null)
            Debug.LogWarning("PruebaBTINulling: no hay ningún PlayerInput en la escena: el participante no podrá ajustar ni confirmar.");

        float rapidez = Mathf.Abs(pares[0].izquierdo.Velocidad);     // velocidad sin signo
        for (int k = 0; k < pares.Length; k++)
        {
            MovementBarsNew3 l = pares[k].izquierdo, r = pares[k].derecho;

            if (l.Ojo != MovementBarsNew3.OjoVisible.Izquierdo)
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: {l.name} no tiene Ojo = Izquierdo.");
            if (r.Ojo != MovementBarsNew3.OjoVisible.Derecho)
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: {r.name} no tiene Ojo = Derecho.");
            if (l.Semilla != r.Semilla || l.NumeroBarras != r.NumeroBarras)
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: seed / nº de barras distintos entre ojos: cada ojo verá una textura distinta.");
            if (Vector3.Distance(l.transform.position, r.transform.position) > 0.001f)
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: los dos quads no están en la misma posición.");
            if (Quaternion.Angle(l.transform.rotation, r.transform.rotation) > 0.5f)
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: los dos quads no tienen la misma rotación: la textura iría en sentidos distintos en cada ojo.");
            if (Vector3.Distance(l.transform.lossyScale, r.transform.lossyScale) > 0.001f)
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: los dos quads no tienen la misma escala.");

            if (!Mathf.Approximately(l.Velocidad, r.Velocidad))
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: velocidad distinta entre ojos: el desfase cambiará solo durante el ensayo.");
            if (Mathf.Approximately(l.Velocidad, 0f))
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: velocidad 0: sin movimiento el desfase no equivale a ningún retraso.");

            // El signo puede cambiar entre parejas (+0.1 / -0.1), pero el mismo desfase UV solo es el mismo retraso
            // si todas van igual de rápido
            if (!Mathf.Approximately(Mathf.Abs(l.Velocidad), rapidez))
                Debug.LogWarning($"PruebaBTINulling: pareja {k}: va más rápida o más lenta que la pareja 0: el mismo desfase no sería el mismo retraso.");
        }
        if (limiteDesfase >= 0.5f)
            Debug.LogWarning("PruebaBTINulling: limiteDesfase es demasiado grande (la textura se repite cada 1 UV, a partir de 0.5 un lado se confunde con el otro).");
        if (Filtro == null)
            foreach (float od in densidadesOpticas)
                if (od != 0f)
                {
                    Debug.LogWarning("PruebaBTINulling: hay densidades ópticas distintas de 0 pero no hay Filtro asignado; solo se apuntarán en el CSV.");
                    break;
                }

        return true;
    }

    private void GenerarEnsayos()
    {
        ensayos.Clear();

        for (int r = 0; r < repeticiones; r++)
            foreach (float od in densidadesOpticas)
                foreach (float inicio in desfasesIniciales)
                    ensayos.Add(new Ensayo { densidad = od, inicio = inicio });

        if (aleatorizarOrden)
        {
            // Fisher-Yates
            for (int i = ensayos.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (ensayos[i], ensayos[j]) = (ensayos[j], ensayos[i]);
            }
        }
    }

    // ---------- CSV ----------

    // Formato de Excel en español: columnas separadas por ";" y decimales con ","
    private const string SEPARADOR = ";";
    private static readonly NumberFormatInfo formatoNumeros =
        new NumberFormatInfo { NumberDecimalSeparator = "," };

    private void CrearCsv()
    {
        string nombre = NombreCarpetaSeguro(idParticipante);
        // Resultados/BTI/<participante>/
        string carpeta = Path.Combine(CarpetaResultados(), "BTI", nombre);
        Directory.CreateDirectory(carpeta);

        string fecha = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        rutaCsv = Path.Combine(carpeta, $"{nombre}_BTI_{fecha}.csv");

        string cabecera = string.Join(SEPARADOR,
            "ensayo", "densidad_optica", "condicion_inicial_uv", "desfase_inicial_uv", "desfase_final_uv",
            "num_ajustes", "tiempo_s",
            "velocidad_barras", "velocidades_pares", "num_pares", "num_barras", "semilla", "ojos_movidos",
            "paso_grande_uv", "paso_pequeno_uv", "limite_uv");

        // UTF-8 con BOM para que Excel lea bien tildes y eñes
        File.WriteAllText(rutaCsv, cabecera + "\n", Encoding.UTF8);
    }

    private void GuardarFila(int ensayo, Ensayo e, double desfaseInicio, double desfaseFinal, int ajustes, float tiempo)
    {
        bool primeraFila = ensayo == 1;         // los parámetros del estímulo y del ajuste solo en la primera fila
        string fila = string.Join(SEPARADOR,
            ensayo.ToString(),
            e.densidad.ToString(formatoNumeros),
            e.inicio.ToString("F6", formatoNumeros),        // el de la condición, sin la variación aleatoria
            desfaseInicio.ToString("F6", formatoNumeros),   // el que se mostró de verdad
            desfaseFinal.ToString("F6", formatoNumeros),    // el resultado del ajuste
            ajustes.ToString(),
            tiempo.ToString("F3", formatoNumeros),
            primeraFila ? Mathf.Abs(pares[0].izquierdo.Velocidad).ToString(formatoNumeros) : "",   // vueltas/s sin signo: retraso = desfase / esto
            primeraFila ? ListaPorPares(p => p.Velocidad.ToString(formatoNumeros)) : "",          // con signo, un valor por pareja separados por "|"
            primeraFila ? pares.Length.ToString() : "",
            primeraFila ? ListaPorPares(p => p.NumeroBarras.ToString()) : "",
            primeraFila ? ListaPorPares(p => p.Semilla.ToString()) : "",
            primeraFila ? ojosQueSeMueven.ToString() : "",
            primeraFila ? pasoGrande.ToString(formatoNumeros) : "",
            primeraFila ? pasoPequeno.ToString(formatoNumeros) : "",
            primeraFila ? limiteDesfase.ToString(formatoNumeros) : "");

        // Ensayo a ensayo, para no perder datos si algo falla a mitad
        File.AppendAllText(rutaCsv, fila + "\n", Encoding.UTF8);
    }

    private string ListaPorPares(Func<MovementBarsNew3, string> valor)
    {
        var textos = new List<string>();
        foreach (ParBarras p in pares) textos.Add(valor(p.izquierdo));
        return string.Join("|", textos);
    }

    private static string CarpetaResultados()
    {
#if UNITY_EDITOR
        // En el editor: raíz del proyecto, al lado de Assets
        string raiz = Directory.GetParent(Application.dataPath).FullName;
#elif UNITY_ANDROID
        string raiz = Application.persistentDataPath;
#else
        // En una build de PC: la carpeta donde está el .exe
        string raiz = Directory.GetParent(Application.dataPath).FullName;
#endif
        return Path.Combine(raiz, "Resultados");
    }

    private static string NombreCarpetaSeguro(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return "SinNombre";

        foreach (char c in Path.GetInvalidFileNameChars())
            nombre = nombre.Replace(c, '_');

        return nombre.Trim();
    }

    private void Reproducir(AudioClip clip)
    {
        if (clip == null || fuenteAudio == null) return;
        fuenteAudio.PlayOneShot(clip, volumenSonidos);
    }
}
