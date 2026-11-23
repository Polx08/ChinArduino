using UnityEngine;
using UnityEngine.Events;
using System;
using System.Collections;
using System.Collections.Generic;

[Serializable]
public class ObjetoAR
{
    public string nombre;
    public AudioClip audio;
    public List<int> ledsIndices = new List<int>();
    public Color colorLeds = Color.white;
    public KeyCode teclaDebug = KeyCode.None;
}

public class ExperienciaController : MonoBehaviour
{
    enum Estado { EsperandoCaja, Intro, Fase1, EntreFases, Fase2, Final, Terminado }

    [Header("Referencias")]
    public PhoneConnectionServer servidor;
    public ArduinoSerialManager serial;
    public ProximityAudioTrigger cofre;
    public AudioSource audioSource;
    public AudioSource musicaSource;

    [Header("Fase 1")]
    public List<ObjetoAR> fase1 = new List<ObjetoAR>();
    public AudioClip audioFinalFase1;

    [Header("Fase 2")]
    public List<ObjetoAR> fase2 = new List<ObjetoAR>();

    [Header("Final")]
    public AudioClip audioFinal;
    public AudioClip musicaFinal;
    public Color colorAnimacionFinal = Color.white;

    [Header("Mapping")]
    [Tooltip("Se llama al colocar un objeto con (fase, indice). Conecta aqui tu script de mapping")]
    public UnityEvent<int, int> alProyectar;
    [Tooltip("Se llama al empezar la secuencia final")]
    public UnityEvent alIniciarFinal;
    [Tooltip("Se llama al reiniciar la experiencia")]
    public UnityEvent alReiniciar;
    [Tooltip("Se llama cuando se abre la caja")]
    public UnityEvent alAbrirCaja;
    [Tooltip("Se llama cuando el jugador suelta una foto en un cuadro equivocado, con (fase, indice del cuadro)")]
    public UnityEvent<int, int> alError;

    [Header("Sonidos")]
    [Tooltip("Fuente para efectos cortos. Si queda vacia se usa Audio Source")]
    public AudioSource efectosSource;
    [Tooltip("Fuente del sonido ambiente. Si queda vacia se crea sola")]
    public AudioSource ambienteSource;
    public AudioClip sonidoAmbiente;
    [Range(0f, 1f)] public float volumenAmbiente = 0.6f;
    public float segundosFundidoAmbiente = 1.5f;
    public AudioClip sonidoAbrirCaja;
    public AudioClip sonidoCambioFase;
    public AudioClip sonidoFaseCompleta;
    public AudioClip sonidoError;

    [Header("Error")]
    public Color colorError = Color.red;
    public float duracionErrorSegundos = 1f;
    [Tooltip("Simula un error en la fase actual sin telefono")]
    public KeyCode teclaDebugError = KeyCode.R;

    Estado estado = Estado.EsperandoCaja;
    bool reproduciendo = false;
    HashSet<int> colocados = new HashSet<int>();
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

    void Start()
    {
        if (ambienteSource == null && sonidoAmbiente != null)
        {
            ambienteSource = gameObject.AddComponent<AudioSource>();
            ambienteSource.playOnAwake = false;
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

    void Update()
    {
        if (Input.GetKeyDown(teclaDebugError))
        {
            int faseDebug = estado == Estado.Fase1 ? 1 : (estado == Estado.Fase2 ? 2 : 0);

            if (faseDebug == 0)
            {
                Debug.Log("Debug error: solo funciona durante la fase 1 o la fase 2.");
            }
            else
            {
                ProcesarError(faseDebug, -1, 0);
            }
        }

        List<ObjetoAR> lista = ListaActiva();

        if (lista == null)
        {
            return;
        }

        int fase = estado == Estado.Fase1 ? 1 : 2;

        for (int i = 0; i < lista.Count; i++)
        {
            if (lista[i].teclaDebug != KeyCode.None && Input.GetKeyDown(lista[i].teclaDebug))
            {
                ProcesarObjeto(fase, i);
            }
        }
    }

    List<ObjetoAR> ListaActiva()
    {
        if (estado == Estado.Fase1)
        {
            return fase1;
        }

        if (estado == Estado.Fase2)
        {
            return fase2;
        }

        return null;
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
        float duracion = (cofre != null && cofre.clip != null) ? cofre.clip.length : 0f;
        yield return new WaitForSeconds(duracion);
        ComenzarFase(1);
    }

    void ComenzarFase(int fase)
    {
        colocados.Clear();
        estado = fase == 1 ? Estado.Fase1 : Estado.Fase2;

        List<ObjetoAR> lista = fase == 1 ? fase1 : fase2;

        if (lista.Count == 0)
        {
            Debug.LogWarning("La fase " + fase + " no tiene objetos configurados, nunca se va a completar.");
        }

        Efecto(sonidoCambioFase);

        Enviar("FASE:" + fase + ":" + lista.Count);
    }

    void EnviarEstado()
    {
        switch (estado)
        {
            case Estado.Intro:
                Enviar("CAJA_ABIERTA");
                break;
            case Estado.Fase1:
                Enviar("FASE:1:" + fase1.Count);
                break;
            case Estado.EntreFases:
                Enviar("FASE_FIN:1");
                break;
            case Estado.Fase2:
                Enviar("FASE:2:" + fase2.Count);
                break;
            case Estado.Final:
                Enviar("FASE_FIN:2");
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

        if (mensaje.StartsWith("ERROR:"))
        {
            string[] trozos = mensaje.Split(':');

            if (trozos.Length == 4 && int.TryParse(trozos[1], out int faseError) && int.TryParse(trozos[2], out int intento) && int.TryParse(trozos[3], out int cuadro))
            {
                ProcesarError(faseError, intento, cuadro);
            }

            return;
        }

        if (!mensaje.StartsWith("OBJETO:"))
        {
            return;
        }

        string[] partes = mensaje.Split(':');

        if (partes.Length == 3 && int.TryParse(partes[1], out int fase) && int.TryParse(partes[2], out int indice))
        {
            ProcesarObjeto(fase, indice);
        }
    }

    void ProcesarError(int fase, int intento, int cuadro)
    {
        int faseEsperada = estado == Estado.Fase1 ? 1 : (estado == Estado.Fase2 ? 2 : 0);

        if (faseEsperada == 0 || fase != faseEsperada)
        {
            Debug.LogWarning("Error ignorado (fase " + fase + "): ahora no se esperan objetos de esa fase.");
            return;
        }

        Debug.Log("Fase " + fase + ": foto " + intento + " soltada en el cuadro equivocado (" + cuadro + ").");

        if (serial != null)
        {
            int duracionMs = Mathf.RoundToInt(duracionErrorSegundos * 1000f);
            serial.EnviarComando("ERROR:" + ColorUtility.ToHtmlStringRGB(colorError) + ":" + duracionMs);
        }

        Efecto(sonidoError);
        alError?.Invoke(fase, cuadro);
    }

    void Reiniciar()
    {
        StopAllCoroutines();
        cola.Clear();
        colocados.Clear();
        reproduciendo = false;
        estado = Estado.EsperandoCaja;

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

    void ProcesarObjeto(int fase, int indice)
    {
        int faseEsperada = estado == Estado.Fase1 ? 1 : (estado == Estado.Fase2 ? 2 : 0);

        if (faseEsperada == 0 || fase != faseEsperada)
        {
            Debug.LogWarning("Objeto ignorado (fase " + fase + ", indice " + indice + "): ahora no se esperan objetos de esa fase.");
            return;
        }

        List<ObjetoAR> lista = fase == 1 ? fase1 : fase2;

        if (indice < 0 || indice >= lista.Count)
        {
            Debug.LogWarning("Objeto fuera de rango: fase " + fase + ", indice " + indice + " (la lista tiene " + lista.Count + ").");
            return;
        }

        if (!colocados.Add(indice))
        {
            return;
        }

        LogProgreso(fase, lista);
        cola.Enqueue(ReproducirObjeto(fase, indice, lista[indice]));

        if (colocados.Count >= lista.Count)
        {
            Efecto(sonidoFaseCompleta);
            estado = fase == 1 ? Estado.EntreFases : Estado.Final;
            Enviar("FASE_FIN:" + fase);
            cola.Enqueue(fase == 1 ? CerrarFase1() : SecuenciaFinal());
        }

        if (!reproduciendo)
        {
            StartCoroutine(ProcesarCola());
        }
    }

    void LogProgreso(int fase, List<ObjetoAR> lista)
    {
        List<string> pendientes = new List<string>();

        for (int i = 0; i < lista.Count; i++)
        {
            if (!colocados.Contains(i))
            {
                pendientes.Add(string.IsNullOrEmpty(lista[i].nombre) ? "objeto " + i : lista[i].nombre);
            }
        }

        if (pendientes.Count == 0)
        {
            Debug.Log("Fase " + fase + ": todos los objetos colocados.");
        }
        else
        {
            Debug.Log("Fase " + fase + ", faltan (" + pendientes.Count + "): " + string.Join(", ", pendientes));
        }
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

    IEnumerator ReproducirObjeto(int fase, int indice, ObjetoAR objeto)
    {
        alProyectar?.Invoke(fase, indice);

        if (objeto.ledsIndices.Count > 0 && serial != null)
        {
            string indicesStr = string.Join(",", objeto.ledsIndices);
            string colorHex = ColorUtility.ToHtmlStringRGB(objeto.colorLeds);
            serial.EnviarComando("LED:" + indicesStr + ":" + colorHex);
        }

        float duracion = 0f;

        if (audioSource != null && objeto.audio != null)
        {
            audioSource.clip = objeto.audio;
            audioSource.Play();
            duracion = objeto.audio.length;
        }

        yield return new WaitForSeconds(duracion);
    }

    IEnumerator CerrarFase1()
    {
        if (serial != null)
        {
            serial.EnviarComando("LED:OFF");
        }

        if (audioSource != null && audioFinalFase1 != null)
        {
            audioSource.clip = audioFinalFase1;
            audioSource.Play();
            yield return new WaitForSeconds(audioFinalFase1.length);
        }

        ComenzarFase(2);
    }

    IEnumerator SecuenciaFinal()
    {
        float duracionAudio = audioFinal != null ? audioFinal.length : 0f;
        float duracionMusica = musicaFinal != null ? musicaFinal.length : 0f;
        float duracionTotal = Mathf.Max(duracionAudio, duracionMusica);

        alIniciarFinal?.Invoke();

        if (serial != null)
        {
            string colorHex = ColorUtility.ToHtmlStringRGB(colorAnimacionFinal);
            int duracionMs = Mathf.RoundToInt(duracionTotal * 1000f);
            serial.EnviarComando("FINAL:" + colorHex + ":" + duracionMs);
        }

        if (audioSource != null && audioFinal != null)
        {
            audioSource.clip = audioFinal;
            audioSource.Play();
        }

        if (musicaSource != null && musicaFinal != null)
        {
            musicaSource.clip = musicaFinal;
            musicaSource.Play();
        }

        yield return new WaitForSeconds(duracionTotal);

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