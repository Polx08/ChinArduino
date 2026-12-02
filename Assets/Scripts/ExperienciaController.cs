using UnityEngine;
using UnityEngine.Events;
using System;
using System.Collections;
using System.Collections.Generic;

[Serializable]
public class FotoExperiencia
{
    public string nombre = "Foto";
    [Tooltip("Audio que suena al completar la foto con su objeto")]
    public AudioClip audio;
    [Tooltip("LEDs que se encienden al colocar la foto")]
    public List<int> ledsIndices = new List<int>();
    public Color colorLeds = Color.white;

    [NonSerialized] public bool colocada;
    [NonSerialized] public bool completa;
}

public class ExperienciaController : MonoBehaviour
{
    enum Estado { EsperandoCaja, Intro, Jugando, Final, Terminado }

    [Header("Referencias")]
    public PhoneConnectionServer servidor;
    public ArduinoSerialManager serial;
    public ProximityAudioTrigger cofre;
    public AudioSource audioSource;
    public AudioSource musicaSource;

    [Header("Fotos (mismo orden que el AR y el mapping)")]
    public List<FotoExperiencia> fotos = new List<FotoExperiencia>();

    [Header("Inicio")]
    [Tooltip("Instrucciones que suenan despues del sonido de la caja. Si queda vacio se usa el Clip del cofre")]
    public AudioClip audioExplicacion;
    [Tooltip("Pausa entre el sonido de la caja y la explicacion")]
    public float pausaAntesExplicacion = 0.3f;

    [Header("Final")]
    public AudioClip audioFinal;
    [Tooltip("Pausa entre el audio final y la musica")]
    public float pausaAntesMusica = 0.3f;
    public AudioClip musicaFinal;
    public Color colorAnimacionFinal = Color.white;

    [Header("Eventos para el mapping")]
    [Tooltip("Se llama al colocar una foto en su cuadro, con el indice de la foto")]
    public UnityEvent<int> alColocarFoto;
    [Tooltip("Se llama al poner el objeto correcto, con el indice de la foto")]
    public UnityEvent<int> alCompletarFoto;
    [Tooltip("Se llama al empezar la secuencia final")]
    public UnityEvent alIniciarFinal;
    [Tooltip("Se llama al reiniciar la experiencia")]
    public UnityEvent alReiniciar;
    [Tooltip("Se llama cuando se abre la caja")]
    public UnityEvent alAbrirCaja;
    [Tooltip("Se llama cuando el jugador se equivoca, con el indice del cuadro")]
    public UnityEvent<int> alError;

    [Header("Sonidos")]
    [Tooltip("Fuente para efectos cortos. Si queda vacia se usa Audio Source")]
    public AudioSource efectosSource;
    [Tooltip("Fuente del sonido ambiente. Si queda vacia se crea sola")]
    public AudioSource ambienteSource;
    public AudioClip sonidoAmbiente;
    [Range(0f, 1f)] public float volumenAmbiente = 0.6f;
    public float segundosFundidoAmbiente = 1.5f;
    public AudioClip sonidoAbrirCaja;
    [Tooltip("Suena al completar cada foto con su objeto, antes de su audio")]
    public AudioClip sonidoRecuerdoCompleto;
    public AudioClip sonidoError;

    [Header("Animaciones del anillo")]
    public Color colorCorrecto = Color.green;
    public float duracionCorrectoSegundos = 1f;
    public Color colorError = Color.red;
    public float duracionErrorSegundos = 1f;

    [Header("Debug sin telefono")]
    [Tooltip("Coloca la siguiente foto o le pone su objeto")]
    public KeyCode teclaDebugPaso = KeyCode.O;
    [Tooltip("Simula un error")]
    public KeyCode teclaDebugError = KeyCode.R;
    [Tooltip("Salta directo al final, completando todas las fotos")]
    public KeyCode teclaDebugFinal = KeyCode.F9;

    Estado estado = Estado.EsperandoCaja;
    bool reproduciendo = false;
    Queue<IEnumerator> cola = new Queue<IEnumerator>();

    void OnEnable()
    {
        if (cofre != null)
        {
            cofre.OnActivado += IniciarExperiencia;
        }

        if (servidor != null)
        {
            servidor.OnMensajeRecibido += ProcesarMensaje;
            servidor.OnTelefonoConectado += EnviarEstado;
        }

        if (serial != null)
        {
            serial.OnConectado += ApagarLeds;
        }
    }

    void OnDisable()
    {
        if (cofre != null)
        {
            cofre.OnActivado -= IniciarExperiencia;
        }

        if (servidor != null)
        {
            servidor.OnMensajeRecibido -= ProcesarMensaje;
            servidor.OnTelefonoConectado -= EnviarEstado;
        }

        if (serial != null)
        {
            serial.OnConectado -= ApagarLeds;
        }
    }

    AudioSource CrearFuente()
    {
        AudioSource fuente = gameObject.AddComponent<AudioSource>();
        fuente.playOnAwake = false;
        return fuente;
    }

    void Start()
    {
        if (audioSource == null)
        {
            audioSource = CrearFuente();
        }

        if (musicaSource == null)
        {
            musicaSource = CrearFuente();
        }

        if (efectosSource == null || efectosSource == audioSource || efectosSource == musicaSource)
        {
            efectosSource = CrearFuente();
        }

        if (ambienteSource == null || ambienteSource == audioSource || ambienteSource == musicaSource || ambienteSource == efectosSource)
        {
            if (ambienteSource != null)
            {
                Debug.LogWarning("ExperienciaController: Ambiente Source comparte AudioSource con otro audio. Se crea uno propio para que no se corten.");
            }

            ambienteSource = CrearFuente();
        }

        if (cofre != null && cofre.audioSource != null && cofre.reproducirClipAlAbrir)
        {
            Debug.LogWarning("ExperienciaController: el cofre tiene activado Reproducir Clip Al Abrir y la explicacion va a sonar dos veces. Desactivalo.");
        }

        if (fotos.Count == 0)
        {
            Debug.LogWarning("ExperienciaController: no hay fotos configuradas, la experiencia nunca se va a completar.");
        }

        IniciarAmbiente();
    }

    void IniciarAmbiente()
    {
        if (ambienteSource == null || sonidoAmbiente == null)
        {
            return;
        }

        ambienteSource.clip = sonidoAmbiente;
        ambienteSource.loop = true;
        ambienteSource.volume = volumenAmbiente;
        ambienteSource.Play();
    }

    IEnumerator FundirAmbiente()
    {
        if (ambienteSource == null || !ambienteSource.isPlaying)
        {
            yield break;
        }

        float inicio = ambienteSource.volume;
        float tiempo = 0f;

        while (tiempo < segundosFundidoAmbiente)
        {
            tiempo += Time.deltaTime;
            ambienteSource.volume = Mathf.Lerp(inicio, 0f, tiempo / Mathf.Max(0.01f, segundosFundidoAmbiente));
            yield return null;
        }

        ambienteSource.Stop();
        ambienteSource.volume = volumenAmbiente;
    }

    void Efecto(AudioClip clip)
    {
        if (clip == null)
        {
            return;
        }

        AudioSource fuente = efectosSource != null ? efectosSource : audioSource;

        if (fuente != null)
        {
            fuente.PlayOneShot(clip);
        }
    }

    void ApagarLeds()
    {
        serial.EnviarComando("LED:OFF");
    }

    void SaltarAlFinal()
    {
        if (estado == Estado.Final || estado == Estado.Terminado)
        {
            Debug.Log("Debug: la experiencia ya esta en el final.");
            return;
        }

        Debug.Log("Debug: saltando al final.");
        StopAllCoroutines();
        cola.Clear();
        reproduciendo = false;

        if (audioSource != null)
        {
            audioSource.Stop();
        }

        if (ambienteSource != null)
        {
            ambienteSource.Stop();
        }

        for (int i = 0; i < fotos.Count; i++)
        {
            fotos[i].colocada = true;
            fotos[i].completa = true;
            alCompletarFoto?.Invoke(i);
        }

        estado = Estado.Final;
        Enviar("FASE_FIN:1");
        cola.Enqueue(SecuenciaFinal());
        StartCoroutine(ProcesarCola());
    }

    void Update()
    {
        if (Input.GetKeyDown(teclaDebugFinal))
        {
            SaltarAlFinal();
            return;
        }

        if (estado != Estado.Jugando)
        {
            if (Input.GetKeyDown(teclaDebugPaso) || Input.GetKeyDown(teclaDebugError))
            {
                Debug.Log("Debug: las teclas de fotos solo funcionan despues de abrir la caja y terminar la explicacion.");
            }

            return;
        }

        if (Input.GetKeyDown(teclaDebugError))
        {
            ProcesarError(-1, 0);
        }

        if (!Input.GetKeyDown(teclaDebugPaso))
        {
            return;
        }

        for (int i = 0; i < fotos.Count; i++)
        {
            if (fotos[i].colocada && !fotos[i].completa)
            {
                CompletarFoto(i);
                return;
            }
        }

        for (int i = 0; i < fotos.Count; i++)
        {
            if (!fotos[i].colocada)
            {
                ColocarFoto(i);
                return;
            }
        }
    }

    void IniciarExperiencia()
    {
        if (estado != Estado.EsperandoCaja)
        {
            return;
        }

        estado = Estado.Intro;
        StartCoroutine(FundirAmbiente());
        Efecto(sonidoAbrirCaja);
        alAbrirCaja?.Invoke();
        Enviar("CAJA_ABIERTA");
        StartCoroutine(IntroYComenzar());
    }

    IEnumerator IntroYComenzar()
    {
        if (sonidoAbrirCaja != null)
        {
            yield return new WaitForSeconds(sonidoAbrirCaja.length);
        }

        AudioClip explicacion = audioExplicacion != null ? audioExplicacion : (cofre != null ? cofre.clip : null);

        if (explicacion != null)
        {
            yield return new WaitForSeconds(pausaAntesExplicacion);
            Debug.Log("Reproduciendo la explicacion (" + explicacion.length.ToString("0.0") + " s).");
            audioSource.clip = explicacion;
            audioSource.loop = false;
            audioSource.Play();
            yield return new WaitForSeconds(explicacion.length);
        }
        else
        {
            Debug.LogWarning("ExperienciaController: no hay audio de explicacion asignado.");
        }

        Comenzar();
    }

    void Comenzar()
    {
        estado = Estado.Jugando;
        Debug.Log("Empiezan las fotos (" + fotos.Count + ").");
        Enviar("FASE:1:" + fotos.Count);
    }

    void EnviarEstado()
    {
        switch (estado)
        {
            case Estado.Intro:
                Enviar("CAJA_ABIERTA");
                break;
            case Estado.Jugando:
                Enviar("FASE:1:" + fotos.Count);
                break;
            case Estado.Final:
                Enviar("FASE_FIN:1");
                break;
            case Estado.Terminado:
                Enviar("FIN");
                break;
        }
    }

    void ProcesarMensaje(string mensaje)
    {
        if (mensaje == "DEBUG:CAJA")
        {
            if (cofre != null)
            {
                cofre.ActivarManual();
            }

            return;
        }

        if (mensaje == "REINICIAR")
        {
            Reiniciar();
            return;
        }

        string[] partes = mensaje.Split(':');

        if (mensaje.StartsWith("FOTO:"))
        {
            if (partes.Length == 2 && int.TryParse(partes[1], out int indiceFoto))
            {
                ColocarFoto(indiceFoto);
            }

            return;
        }

        if (mensaje.StartsWith("OBJETO:"))
        {
            if (partes.Length == 2 && int.TryParse(partes[1], out int indiceObjeto))
            {
                CompletarFoto(indiceObjeto);
            }

            return;
        }

        if (mensaje.StartsWith("ERROR:"))
        {
            if (partes.Length == 3 && int.TryParse(partes[1], out int intento) && int.TryParse(partes[2], out int cuadro))
            {
                ProcesarError(intento, cuadro);
            }

            return;
        }
    }

    bool IndiceValido(int indice, string tipo)
    {
        if (estado != Estado.Jugando)
        {
            Debug.LogWarning(tipo + " " + indice + " ignorado: ahora no se esperan fotos.");
            return false;
        }

        if (indice < 0 || indice >= fotos.Count)
        {
            Debug.LogWarning(tipo + " fuera de rango: " + indice + " (la lista tiene " + fotos.Count + ").");
            return false;
        }

        return true;
    }

    void ColocarFoto(int indice)
    {
        if (!IndiceValido(indice, "Foto"))
        {
            return;
        }

        FotoExperiencia foto = fotos[indice];

        if (foto.colocada)
        {
            return;
        }

        foto.colocada = true;
        Debug.Log("Foto " + indice + " (" + foto.nombre + ") colocada. Falta su objeto.");

        if (foto.ledsIndices.Count > 0 && serial != null)
        {
            string indicesStr = string.Join(",", foto.ledsIndices);
            serial.EnviarComando("LED:" + indicesStr + ":" + ColorUtility.ToHtmlStringRGB(foto.colorLeds));
        }

        alColocarFoto?.Invoke(indice);
    }

    void CompletarFoto(int indice)
    {
        if (!IndiceValido(indice, "Objeto"))
        {
            return;
        }

        FotoExperiencia foto = fotos[indice];

        if (foto.completa)
        {
            return;
        }

        if (!foto.colocada)
        {
            ColocarFoto(indice);
        }

        foto.completa = true;
        LogProgreso();
        cola.Enqueue(ReproducirFoto(indice, foto));

        if (TodasCompletas())
        {
            estado = Estado.Final;
            Enviar("FASE_FIN:1");
            cola.Enqueue(SecuenciaFinal());
        }

        if (!reproduciendo)
        {
            StartCoroutine(ProcesarCola());
        }
    }

    bool TodasCompletas()
    {
        foreach (FotoExperiencia foto in fotos)
        {
            if (!foto.completa)
            {
                return false;
            }
        }

        return fotos.Count > 0;
    }

    void LogProgreso()
    {
        List<string> pendientes = new List<string>();

        for (int i = 0; i < fotos.Count; i++)
        {
            if (!fotos[i].completa)
            {
                pendientes.Add(string.IsNullOrEmpty(fotos[i].nombre) ? "foto " + i : fotos[i].nombre);
            }
        }

        if (pendientes.Count == 0)
        {
            Debug.Log("Todas las fotos completas.");
        }
        else
        {
            Debug.Log("Faltan (" + pendientes.Count + "): " + string.Join(", ", pendientes));
        }
    }

    void ProcesarError(int intento, int cuadro)
    {
        if (estado != Estado.Jugando)
        {
            Debug.LogWarning("Error ignorado: ahora no se esperan fotos.");
            return;
        }

        Debug.Log("Error: pieza " + intento + " soltada en el cuadro equivocado (" + cuadro + ").");

        if (serial != null)
        {
            int duracionMs = Mathf.RoundToInt(duracionErrorSegundos * 1000f);
            serial.EnviarComando("ERROR:" + ColorUtility.ToHtmlStringRGB(colorError) + ":" + duracionMs);
        }

        Efecto(sonidoError);
        alError?.Invoke(cuadro);
    }

    void Reiniciar()
    {
        StopAllCoroutines();
        cola.Clear();
        reproduciendo = false;
        estado = Estado.EsperandoCaja;

        foreach (FotoExperiencia foto in fotos)
        {
            foto.colocada = false;
            foto.completa = false;
        }

        if (audioSource != null)
        {
            audioSource.Stop();
        }

        if (musicaSource != null)
        {
            musicaSource.Stop();
        }

        if (efectosSource != null)
        {
            efectosSource.Stop();
        }

        if (ambienteSource != null)
        {
            ambienteSource.volume = volumenAmbiente;
        }

        IniciarAmbiente();

        if (serial != null)
        {
            serial.EnviarComando("LED:OFF");
        }

        if (cofre != null)
        {
            cofre.Reiniciar();
        }

        alReiniciar?.Invoke();
        Debug.Log("Experiencia reiniciada, esperando la apertura del cofre.");
        Enviar("REINICIO");
    }

    IEnumerator ProcesarCola()
    {
        reproduciendo = true;

        while (cola.Count > 0)
        {
            yield return cola.Dequeue();
        }

        reproduciendo = false;
    }

    IEnumerator ReproducirFoto(int indice, FotoExperiencia foto)
    {
        alCompletarFoto?.Invoke(indice);

        if (serial != null)
        {
            int duracionMs = Mathf.RoundToInt(duracionCorrectoSegundos * 1000f);
            serial.EnviarComando("CORRECTO:" + ColorUtility.ToHtmlStringRGB(colorCorrecto) + ":" + duracionMs);
        }

        Efecto(sonidoRecuerdoCompleto);

        float duracion = 0f;

        if (audioSource != null && foto.audio != null)
        {
            audioSource.clip = foto.audio;
            audioSource.Play();
            duracion = foto.audio.length;
        }

        yield return new WaitForSeconds(duracion);
    }

    IEnumerator SecuenciaFinal()
    {
        alIniciarFinal?.Invoke();

        if (audioFinal != null)
        {
            Debug.Log("Reproduciendo el audio final (" + audioFinal.length.ToString("0.0") + " s).");
            audioSource.clip = audioFinal;
            audioSource.loop = false;
            audioSource.Play();
            yield return new WaitForSeconds(audioFinal.length);
            yield return new WaitForSeconds(pausaAntesMusica);
        }

        float duracionMusica = musicaFinal != null ? musicaFinal.length : 0f;

        if (serial != null && duracionMusica > 0f)
        {
            string colorHex = ColorUtility.ToHtmlStringRGB(colorAnimacionFinal);
            int duracionMs = Mathf.RoundToInt(duracionMusica * 1000f);
            serial.EnviarComando("FINAL:" + colorHex + ":" + duracionMs);
        }

        if (musicaFinal != null)
        {
            Debug.Log("Reproduciendo la musica final (" + duracionMusica.ToString("0.0") + " s).");
            musicaSource.clip = musicaFinal;
            musicaSource.loop = false;
            musicaSource.Play();
        }

        yield return new WaitForSeconds(duracionMusica);

        estado = Estado.Terminado;
        Enviar("FIN");
    }

    void Enviar(string mensaje)
    {
        if (servidor != null)
        {
            servidor.EnviarAlTelefono(mensaje);
        }
    }
}
