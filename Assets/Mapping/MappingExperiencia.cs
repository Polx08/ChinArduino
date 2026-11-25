using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

public class MappingExperiencia : MonoBehaviour
{
    [Serializable]
    public class ContenidoSuperficie
    {
        public string nombreSuperficie = "Superficie_01";
        public Texture imagen;
        public VideoClip video;
    }

    [Serializable]
    public class FotoMapping
    {
        public string nombre = "Foto";
        public string nombreSuperficie = "Superficie_01";
        [Tooltip("Se proyecta al colocar la foto")]
        public Texture foto;
        [Tooltip("Reemplaza a la foto al poner el objeto correcto")]
        public Texture fotoActualizada;
        [Tooltip("Opcional. Si se asigna, se usa en vez de la foto actualizada y se reproduce en loop")]
        public VideoClip videoActualizado;
    }

    [Header("Referencias")]
    public MultiSurfaceMappingController editor;
    public ExperienciaController experiencia;
    [Tooltip("El servidor queda apagado hasta terminar la calibracion")]
    public PhoneConnectionServer servidor;

    [Header("Siempre proyectadas desde el inicio")]
    public List<ContenidoSuperficie> fijas = new List<ContenidoSuperficie>();

    [Header("Fotos (mismo orden que la lista de ExperienciaController y del AR)")]
    public List<FotoMapping> fotos = new List<FotoMapping>();

    [Header("Final (se muestra durante la secuencia final)")]
    public List<ContenidoSuperficie> contenidoFinal = new List<ContenidoSuperficie>();

    [Header("Aparicion")]
    [Tooltip("Si esta activo, las imagenes fijas aparecen recien al abrir la caja. Si no, desde que termina la calibracion")]
    public bool fijasAlAbrirCaja = false;
    public AudioSource audioSource;
    public AudioClip sonidoAparicion;

    [Header("Error")]
    public Color colorError = new Color(1f, 0.15f, 0.15f, 1f);
    public float duracionError = 1f;
    public int destellosError = 3;

    [Header("Calibracion")]
    public KeyCode teclaCalibracion = KeyCode.F3;

    [Header("Debug sin proyector ni telefono")]
    public bool modoDebug = true;
    public KeyCode teclaDebugSiguiente = KeyCode.F5;
    public KeyCode teclaDebugReiniciar = KeyCode.F6;
    public KeyCode teclaDebugError = KeyCode.F7;

    readonly Dictionary<string, Texture> estado = new Dictionary<string, Texture>();
    readonly Dictionary<string, VideoPlayer> reproductores = new Dictionary<string, VideoPlayer>();
    readonly Dictionary<string, RenderTexture> texturasVideo = new Dictionary<string, RenderTexture>();

    Texture2D vacio;
    bool calibrando = true;
    bool listo = false;
    bool experienciaIniciada = false;
    int pasoDebug = 0;
    GUIStyle estiloDebug;
    readonly Dictionary<string, Coroutine> destellos = new Dictionary<string, Coroutine>();

    void Awake()
    {
        vacio = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        vacio.SetPixel(0, 0, Color.clear);
        vacio.Apply();

        if (servidor != null)
        {
            servidor.enabled = false;
        }
    }

    void OnEnable()
    {
        if (experiencia != null)
        {
            experiencia.alColocarFoto.AddListener(ColocarFoto);
            experiencia.alCompletarFoto.AddListener(CompletarFoto);
            experiencia.alIniciarFinal.AddListener(IniciarFinal);
            experiencia.alReiniciar.AddListener(Reiniciar);
            experiencia.alAbrirCaja.AddListener(AlAbrirCaja);
            experiencia.alError.AddListener(MostrarError);
        }
    }

    void OnDisable()
    {
        if (experiencia != null)
        {
            experiencia.alColocarFoto.RemoveListener(ColocarFoto);
            experiencia.alCompletarFoto.RemoveListener(CompletarFoto);
            experiencia.alIniciarFinal.RemoveListener(IniciarFinal);
            experiencia.alReiniciar.RemoveListener(Reiniciar);
            experiencia.alAbrirCaja.RemoveListener(AlAbrirCaja);
            experiencia.alError.RemoveListener(MostrarError);
        }
    }

    IEnumerator Start()
    {
        if (editor == null)
        {
            editor = FindFirstObjectByType<MultiSurfaceMappingController>();
        }

        if (editor == null)
        {
            Debug.LogError("MappingExperiencia: falta asignar el editor de mapping.");
            yield break;
        }

        yield return null;

        EstadoInicial();
        listo = true;
        Debug.Log("Mapping en calibracion. Ajusta las superficies, ENTER para guardar y " + teclaCalibracion + " para empezar.");
    }

    void Update()
    {
        if (!listo)
        {
            return;
        }

        if (Input.GetKeyDown(teclaCalibracion))
        {
            if (calibrando)
            {
                TerminarCalibracion();
            }
            else
            {
                EntrarCalibracion();
            }
        }

        if (!modoDebug || calibrando)
        {
            return;
        }

        if (Input.GetKeyDown(teclaDebugSiguiente))
        {
            DebugSiguiente();
        }

        if (Input.GetKeyDown(teclaDebugReiniciar))
        {
            Reiniciar();
        }

        if (Input.GetKeyDown(teclaDebugError))
        {
            MostrarError(0);
        }
    }

    void TerminarCalibracion()
    {
        calibrando = false;
        editor.EstablecerEdicion(false);

        if (experienciaIniciada)
        {
            VolcarEstado();
        }
        else
        {
            EstadoInicial();

            if (!fijasAlAbrirCaja)
            {
                SonidoAparicion();
            }
        }

        if (servidor != null && !servidor.enabled)
        {
            servidor.enabled = true;
        }

        Debug.Log("Mapping: calibracion terminada, proyeccion activa.");
    }

    void DetenerDestellos()
    {
        foreach (KeyValuePair<string, Coroutine> par in destellos)
        {
            if (par.Value != null)
            {
                StopCoroutine(par.Value);
            }

            editor.TenirSuperficie(par.Key, Color.white);
        }

        destellos.Clear();
    }

    void EntrarCalibracion()
    {
        DetenerDestellos();
        calibrando = true;
        editor.EstablecerEdicion(true);

        foreach (string nombre in editor.ObtenerNombresSuperficies())
        {
            editor.CambiarContenido(nombre, null);
        }

        Debug.Log("Mapping: modo calibracion.");
    }

    FotoMapping FotoEn(int indice)
    {
        if (indice < 0 || indice >= fotos.Count || fotos[indice] == null)
        {
            Debug.LogWarning("Mapping: no hay contenido para la foto " + indice + ".");
            return null;
        }

        return fotos[indice];
    }

    public void ColocarFoto(int indice)
    {
        FotoMapping entrada = FotoEn(indice);

        if (entrada == null)
        {
            return;
        }

        experienciaIniciada = true;
        ContenidoSuperficie contenido = new ContenidoSuperficie();
        contenido.nombreSuperficie = entrada.nombreSuperficie;
        contenido.imagen = entrada.foto;
        Aplicar(contenido);
        Debug.Log("Mapping: foto " + indice + " (" + entrada.nombre + ") en " + entrada.nombreSuperficie + ".");
    }

    public void CompletarFoto(int indice)
    {
        FotoMapping entrada = FotoEn(indice);

        if (entrada == null)
        {
            return;
        }

        experienciaIniciada = true;
        ContenidoSuperficie contenido = new ContenidoSuperficie();
        contenido.nombreSuperficie = entrada.nombreSuperficie;
        contenido.imagen = entrada.fotoActualizada != null ? entrada.fotoActualizada : entrada.foto;
        contenido.video = entrada.videoActualizado;
        Aplicar(contenido);
        Debug.Log("Mapping: foto " + indice + " (" + entrada.nombre + ") actualizada.");
    }

    public void IniciarFinal()
    {
        experienciaIniciada = true;

        foreach (ContenidoSuperficie contenido in contenidoFinal)
        {
            Aplicar(contenido);
        }

        Debug.Log("Mapping: contenido final.");
    }

    public void Reiniciar()
    {
        if (!listo)
        {
            return;
        }

        experienciaIniciada = false;
        pasoDebug = 0;
        EstadoInicial();
        Debug.Log("Mapping: reiniciado al estado inicial.");
    }

    public void AlAbrirCaja()
    {
        if (!listo || !fijasAlAbrirCaja)
        {
            return;
        }

        experienciaIniciada = true;

        foreach (ContenidoSuperficie contenido in fijas)
        {
            Aplicar(contenido);
        }

        SonidoAparicion();
        Debug.Log("Mapping: aparecen las imagenes fijas.");
    }

    void SonidoAparicion()
    {
        if (sonidoAparicion == null)
        {
            return;
        }

        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
        }

        audioSource.PlayOneShot(sonidoAparicion);
    }

    public void MostrarError(int cuadro)
    {
        if (!listo || calibrando)
        {
            return;
        }

        if (cuadro < 0 || cuadro >= fotos.Count || fotos[cuadro] == null || string.IsNullOrWhiteSpace(fotos[cuadro].nombreSuperficie))
        {
            Debug.LogWarning("Mapping: no se sabe que superficie marcar en rojo (cuadro " + cuadro + ").");
            return;
        }

        string nombre = fotos[cuadro].nombreSuperficie;
        Coroutine anterior;

        if (destellos.TryGetValue(nombre, out anterior) && anterior != null)
        {
            StopCoroutine(anterior);
        }

        destellos[nombre] = StartCoroutine(DestelloError(nombre));
    }

    IEnumerator DestelloError(string nombre)
    {
        int cantidad = Mathf.Max(1, destellosError);
        float medio = duracionError / (cantidad * 2f);

        for (int i = 0; i < cantidad; i++)
        {
            Texture actual;

            if (!estado.TryGetValue(nombre, out actual) || actual == null || actual == vacio)
            {
                actual = Texture2D.whiteTexture;
            }

            editor.CambiarContenido(nombre, actual);
            editor.TenirSuperficie(nombre, colorError);
            yield return new WaitForSeconds(medio);

            RestaurarSuperficie(nombre);
            yield return new WaitForSeconds(medio);
        }

        RestaurarSuperficie(nombre);
        destellos.Remove(nombre);
    }

    void RestaurarSuperficie(string nombre)
    {
        editor.TenirSuperficie(nombre, Color.white);
        Texture actual;

        if (!estado.TryGetValue(nombre, out actual) || actual == null)
        {
            actual = vacio;
        }

        editor.CambiarContenido(nombre, actual);
    }

    void DebugSiguiente()
    {
        if (fijasAlAbrirCaja && !experienciaIniciada)
        {
            AlAbrirCaja();
            return;
        }

        int totalPasos = fotos.Count * 2;

        if (pasoDebug < totalPasos)
        {
            int indice = pasoDebug / 2;

            if (pasoDebug % 2 == 0)
            {
                ColocarFoto(indice);
            }
            else
            {
                CompletarFoto(indice);
            }
        }
        else if (pasoDebug == totalPasos)
        {
            IniciarFinal();
        }
        else
        {
            Debug.Log("Mapping debug: no quedan pasos. " + teclaDebugReiniciar + " para reiniciar.");
            return;
        }

        pasoDebug++;
    }

    void EstadoInicial()
    {
        foreach (KeyValuePair<string, VideoPlayer> par in reproductores)
        {
            par.Value.Stop();
        }

        DetenerDestellos();
        estado.Clear();

        foreach (string nombre in editor.ObtenerNombresSuperficies())
        {
            Asignar(nombre, vacio);
        }

        if (fijasAlAbrirCaja)
        {
            return;
        }

        foreach (ContenidoSuperficie contenido in fijas)
        {
            Aplicar(contenido);
        }
    }

    void VolcarEstado()
    {
        foreach (string nombre in editor.ObtenerNombresSuperficies())
        {
            if (!estado.ContainsKey(nombre))
            {
                estado[nombre] = vacio;
            }
        }

        foreach (KeyValuePair<string, Texture> par in estado)
        {
            if (!editor.CambiarContenido(par.Key, par.Value))
            {
                Debug.LogWarning("Mapping: superficie no encontrada: " + par.Key);
            }
        }
    }

    void Aplicar(ContenidoSuperficie contenido)
    {
        if (contenido == null || string.IsNullOrWhiteSpace(contenido.nombreSuperficie))
        {
            return;
        }

        string nombre = contenido.nombreSuperficie;

        if (contenido.video != null)
        {
            Asignar(nombre, PrepararVideo(nombre, contenido.video));
            return;
        }

        DetenerVideo(nombre);
        Asignar(nombre, contenido.imagen != null ? contenido.imagen : vacio);
    }

    void Asignar(string nombre, Texture textura)
    {
        estado[nombre] = textura;

        if (calibrando)
        {
            return;
        }

        if (!editor.CambiarContenido(nombre, textura))
        {
            Debug.LogWarning("Mapping: superficie no encontrada: " + nombre);
        }
    }

    Texture PrepararVideo(string nombre, VideoClip clip)
    {
        VideoPlayer reproductor;

        if (!reproductores.TryGetValue(nombre, out reproductor))
        {
            GameObject objeto = new GameObject("Video_" + nombre);
            objeto.transform.SetParent(transform, false);
            reproductor = objeto.AddComponent<VideoPlayer>();
            reproductor.playOnAwake = false;
            reproductor.isLooping = true;
            reproductor.renderMode = VideoRenderMode.RenderTexture;
            reproductor.audioOutputMode = VideoAudioOutputMode.None;
            reproductores[nombre] = reproductor;
        }

        int ancho = Mathf.Max(16, (int)clip.width);
        int alto = Mathf.Max(16, (int)clip.height);
        RenderTexture textura;

        if (!texturasVideo.TryGetValue(nombre, out textura) || textura.width != ancho || textura.height != alto)
        {
            reproductor.Stop();
            reproductor.targetTexture = null;

            if (textura != null)
            {
                textura.Release();
                Destroy(textura);
            }

            textura = new RenderTexture(ancho, alto, 0);
            textura.name = "Video_" + nombre;
            texturasVideo[nombre] = textura;
        }

        RenderTexture anterior = RenderTexture.active;
        RenderTexture.active = textura;
        GL.Clear(true, true, Color.clear);
        RenderTexture.active = anterior;

        reproductor.Stop();
        reproductor.clip = clip;
        reproductor.targetTexture = textura;
        reproductor.Play();

        return textura;
    }

    void DetenerVideo(string nombre)
    {
        VideoPlayer reproductor;

        if (reproductores.TryGetValue(nombre, out reproductor))
        {
            reproductor.Stop();
        }
    }

    void OnGUI()
    {
        if (!listo || (!calibrando && !modoDebug))
        {
            return;
        }

        if (estiloDebug == null)
        {
            estiloDebug = new GUIStyle(GUI.skin.label);
            estiloDebug.fontSize = 16;
            estiloDebug.normal.textColor = Color.yellow;
        }

        string texto;

        if (calibrando)
        {
            texto = "CALIBRACION | ENTER: guardar | " + teclaCalibracion + ": empezar la experiencia";
        }
        else
        {
            int total = fotos.Count * 2 + 1;
            texto = "MAPPING DEBUG | paso " + Mathf.Min(pasoDebug, total) + " de " + total + " | " + teclaDebugSiguiente + ": siguiente | " + teclaDebugReiniciar + ": reiniciar | " + teclaDebugError + ": error | " + teclaCalibracion + ": calibrar";
        }

        GUI.Label(new Rect(12, Screen.height - 34, Screen.width - 24, 28), texto, estiloDebug);
    }

    void OnDestroy()
    {
        foreach (KeyValuePair<string, RenderTexture> par in texturasVideo)
        {
            if (par.Value != null)
            {
                par.Value.Release();
                Destroy(par.Value);
            }
        }

        if (vacio != null)
        {
            Destroy(vacio);
        }
    }
}
