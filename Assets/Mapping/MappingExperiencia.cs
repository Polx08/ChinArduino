using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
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
        [Tooltip("Opcional. Imagen que se ve antes de colocar la foto. Si queda vacia se usa la misma foto, atenuada")]
        public Texture pista;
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

    [Header("Final a pantalla completa (no necesita superficie)")]
    [Tooltip("Imagen que cubre toda la pantalla al empezar el final")]
    public Texture imagenFinalPantalla;
    [Tooltip("Opcional. Si se asigna, se usa en vez de la imagen y se reproduce en loop")]
    public VideoClip videoFinalPantalla;
    [Tooltip("Si esta activo, la imagen cubre la pantalla sin deformarse (puede recortar los bordes)")]
    public bool mantenerProporcionFinal = true;
    public float segundosAparicionFinal = 1.5f;

    public enum ModoMascara { Negro, Color, Pulso, Ondas }

    [Header("Marcos (se activan por superficie con la tecla B en la calibracion)")]
    [Tooltip("Negro: el marco queda sin luz. Color: luz fija. Pulso: la luz respira. Ondas: ondas que salen del centro")]
    public ModoMascara modoMascara = ModoMascara.Ondas;
    public Color colorMascara = Color.white;
    [Tooltip("Color entre ondas o en el punto mas bajo del pulso")]
    public Color colorBaseMascara = new Color(0.08f, 0.08f, 0.1f, 1f);
    [Range(0f, 1f)] public float intensidadMascara = 0.8f;
    [Tooltip("Cantidad de ondas visibles desde el centro hasta el borde")]
    public float frecuenciaOndas = 3f;
    [Tooltip("Ondas por segundo en el modo Ondas, o pulsos por segundo en el modo Pulso")]
    public float velocidadMascara = 0.5f;
    [Tooltip("Que tan finas son las ondas (mas alto = lineas mas delgadas)")]
    public float nitidezOndas = 3f;

    [Header("Pistas")]
    [Tooltip("Antes de colocar cada foto, su cuadro muestra la pista atenuada para saber donde va")]
    public bool mostrarPistas = true;
    [Range(0.05f, 1f)] public float opacidadPista = 0.35f;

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
    Texture2D negro;
    Texture2D texturaMascara;
    Color32[] pixelesMascara;
    ModoMascara ultimoModo;
    const int ResolucionMascara = 96;
    bool calibrando = true;
    bool listo = false;
    bool experienciaIniciada = false;
    int pasoDebug = 0;
    GUIStyle estiloDebug;
    readonly Dictionary<string, Coroutine> destellos = new Dictionary<string, Coroutine>();
    readonly Dictionary<string, Color> tintes = new Dictionary<string, Color>();
    GameObject canvasFinal;
    RawImage imagenFinal;
    AspectRatioFitter ajusteFinal;
    VideoPlayer reproductorFinal;
    RenderTexture texturaVideoFinal;
    Coroutine aparicionFinal;

    void Awake()
    {
        vacio = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        vacio.SetPixel(0, 0, Color.clear);
        vacio.Apply();

        negro = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        negro.SetPixel(0, 0, Color.black);
        negro.Apply();

        texturaMascara = new Texture2D(ResolucionMascara, ResolucionMascara, TextureFormat.RGBA32, false);
        texturaMascara.wrapMode = TextureWrapMode.Clamp;
        texturaMascara.filterMode = FilterMode.Bilinear;
        pixelesMascara = new Color32[ResolucionMascara * ResolucionMascara];
        ultimoModo = modoMascara;
        ActualizarTexturaMascara();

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

        OrdenarCapas();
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

        if (modoMascara != ultimoModo)
        {
            ultimoModo = modoMascara;
            AplicarMascaras();
        }

        if (!calibrando && (modoMascara == ModoMascara.Pulso || modoMascara == ModoMascara.Ondas))
        {
            ActualizarTexturaMascara();
        }
        else if (!calibrando && modoMascara == ModoMascara.Color && Application.isEditor)
        {
            ActualizarTexturaMascara();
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

    void OrdenarCapas()
    {
        Dictionary<string, int> prioridades = new Dictionary<string, int>();

        foreach (ContenidoSuperficie contenido in fijas)
        {
            if (contenido != null && !string.IsNullOrWhiteSpace(contenido.nombreSuperficie))
            {
                prioridades[contenido.nombreSuperficie] = 0;
            }
        }

        foreach (FotoMapping entrada in fotos)
        {
            if (entrada != null && !string.IsNullOrWhiteSpace(entrada.nombreSuperficie))
            {
                prioridades[entrada.nombreSuperficie] = 2;
            }
        }

        foreach (ContenidoSuperficie contenido in contenidoFinal)
        {
            if (contenido != null && !string.IsNullOrWhiteSpace(contenido.nombreSuperficie))
            {
                prioridades[contenido.nombreSuperficie] = 3;
            }
        }

        editor.OrdenarCapas(prioridades);
    }

    void AplicarMascaras()
    {
        ActualizarTexturaMascara();
        editor.EstablecerContenidoMarcos(modoMascara == ModoMascara.Negro ? (Texture)negro : texturaMascara);
    }

    void ActualizarTexturaMascara()
    {
        if (texturaMascara == null || modoMascara == ModoMascara.Negro)
        {
            return;
        }

        Color baseColor = colorBaseMascara;
        Color luz = colorMascara * intensidadMascara;
        luz.a = 1f;
        baseColor.a = 1f;
        float tiempo = Time.time * velocidadMascara;

        if (modoMascara == ModoMascara.Color || modoMascara == ModoMascara.Pulso)
        {
            Color plano = luz;

            if (modoMascara == ModoMascara.Pulso)
            {
                float pulso = 0.5f + 0.5f * Mathf.Sin(tiempo * Mathf.PI * 2f);
                plano = Color.Lerp(baseColor, luz, pulso);
            }

            Color32 plano32 = plano;

            for (int i = 0; i < pixelesMascara.Length; i++)
            {
                pixelesMascara[i] = plano32;
            }
        }
        else
        {
            float escala = 1f / (ResolucionMascara - 1);

            for (int y = 0; y < ResolucionMascara; y++)
            {
                float dy = y * escala - 0.5f;

                for (int x = 0; x < ResolucionMascara; x++)
                {
                    float dx = x * escala - 0.5f;
                    float distancia = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float onda = 0.5f + 0.5f * Mathf.Sin((distancia * frecuenciaOndas - tiempo) * Mathf.PI * 2f);
                    onda = Mathf.Pow(onda, Mathf.Max(0.1f, nitidezOndas));
                    pixelesMascara[y * ResolucionMascara + x] = Color.Lerp(baseColor, luz, onda);
                }
            }
        }

        texturaMascara.SetPixels32(pixelesMascara);
        texturaMascara.Apply(false);
    }

    void TerminarCalibracion()
    {
        OrdenarCapas();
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

            editor.TenirSuperficie(par.Key, TinteDe(par.Key));
        }

        destellos.Clear();
    }

    void EntrarCalibracion()
    {
        OcultarFinalPantalla();
        DetenerDestellos();
        calibrando = true;
        editor.EstablecerEdicion(true);

        foreach (string nombre in editor.ObtenerNombresSuperficies())
        {
            editor.CambiarContenido(nombre, null);
            editor.TenirSuperficie(nombre, Color.white);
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
        Tenir(entrada.nombreSuperficie, Color.white);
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
        Tenir(entrada.nombreSuperficie, Color.white);
        Debug.Log("Mapping: foto " + indice + " (" + entrada.nombre + ") actualizada.");
    }

    public void IniciarFinal()
    {
        experienciaIniciada = true;

        foreach (ContenidoSuperficie contenido in contenidoFinal)
        {
            Aplicar(contenido);
        }

        MostrarFinalPantalla();
        Debug.Log("Mapping: contenido final.");
    }

    void CrearFinalPantalla()
    {
        if (canvasFinal != null)
        {
            return;
        }

        canvasFinal = new GameObject("Final_Pantalla_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasFinal.transform.SetParent(transform, false);
        Canvas canvas = canvasFinal.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 300;

        GameObject fondo = new GameObject("Fondo", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fondo.transform.SetParent(canvasFinal.transform, false);
        RectTransform rectFondo = fondo.GetComponent<RectTransform>();
        rectFondo.anchorMin = Vector2.zero;
        rectFondo.anchorMax = Vector2.one;
        rectFondo.offsetMin = Vector2.zero;
        rectFondo.offsetMax = Vector2.zero;
        Image imagenFondo = fondo.GetComponent<Image>();
        imagenFondo.color = Color.black;
        imagenFondo.raycastTarget = false;

        GameObject contenidoImagen = new GameObject("Imagen", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(AspectRatioFitter));
        contenidoImagen.transform.SetParent(canvasFinal.transform, false);
        RectTransform rect = contenidoImagen.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        imagenFinal = contenidoImagen.GetComponent<RawImage>();
        imagenFinal.raycastTarget = false;
        ajusteFinal = contenidoImagen.GetComponent<AspectRatioFitter>();

        canvasFinal.SetActive(false);
    }

    void MostrarFinalPantalla()
    {
        if (imagenFinalPantalla == null && videoFinalPantalla == null)
        {
            return;
        }

        CrearFinalPantalla();
        canvasFinal.SetActive(true);
        Texture textura = imagenFinalPantalla;
        float ancho = imagenFinalPantalla != null ? imagenFinalPantalla.width : 16f;
        float alto = imagenFinalPantalla != null ? imagenFinalPantalla.height : 9f;

        if (videoFinalPantalla != null)
        {
            if (reproductorFinal == null)
            {
                reproductorFinal = canvasFinal.AddComponent<VideoPlayer>();
                reproductorFinal.playOnAwake = false;
                reproductorFinal.isLooping = true;
                reproductorFinal.renderMode = VideoRenderMode.RenderTexture;
                reproductorFinal.audioOutputMode = VideoAudioOutputMode.None;
            }

            ancho = Mathf.Max(16, (int)videoFinalPantalla.width);
            alto = Mathf.Max(16, (int)videoFinalPantalla.height);

            if (texturaVideoFinal == null || texturaVideoFinal.width != (int)ancho || texturaVideoFinal.height != (int)alto)
            {
                if (texturaVideoFinal != null)
                {
                    reproductorFinal.targetTexture = null;
                    texturaVideoFinal.Release();
                    Destroy(texturaVideoFinal);
                }

                texturaVideoFinal = new RenderTexture((int)ancho, (int)alto, 0);
            }

            reproductorFinal.clip = videoFinalPantalla;
            reproductorFinal.targetTexture = texturaVideoFinal;
            reproductorFinal.errorReceived -= ErrorVideoFinal;
            reproductorFinal.errorReceived += ErrorVideoFinal;
            reproductorFinal.Play();
            textura = texturaVideoFinal;
            Debug.Log("Mapping: video final " + videoFinalPantalla.name + " (" + (int)ancho + " x " + (int)alto + ").");
        }

        imagenFinal.texture = textura;
        ajusteFinal.aspectMode = mantenerProporcionFinal ? AspectRatioFitter.AspectMode.EnvelopeParent : AspectRatioFitter.AspectMode.None;
        ajusteFinal.aspectRatio = ancho / Mathf.Max(1f, alto);

        if (!mantenerProporcionFinal)
        {
            RectTransform rect = imagenFinal.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        canvasFinal.SetActive(true);

        if (aparicionFinal != null)
        {
            StopCoroutine(aparicionFinal);
        }

        aparicionFinal = StartCoroutine(AparecerFinal());
    }

    void ErrorVideoFinal(VideoPlayer reproductor, string mensaje)
    {
        Debug.LogError("Mapping: el video final no se pudo reproducir: " + mensaje + ". Revisa que sea MP4 con codec H.264.");
    }

    IEnumerator AparecerFinal()
    {
        CanvasGroup grupo = canvasFinal.GetComponent<CanvasGroup>();

        if (grupo == null)
        {
            grupo = canvasFinal.AddComponent<CanvasGroup>();
        }

        grupo.blocksRaycasts = false;
        float tiempo = 0f;

        while (tiempo < segundosAparicionFinal)
        {
            tiempo += Time.deltaTime;
            grupo.alpha = Mathf.Clamp01(tiempo / Mathf.Max(0.01f, segundosAparicionFinal));
            yield return null;
        }

        grupo.alpha = 1f;
        aparicionFinal = null;
    }

    void OcultarFinalPantalla()
    {
        if (aparicionFinal != null)
        {
            StopCoroutine(aparicionFinal);
            aparicionFinal = null;
        }

        if (reproductorFinal != null)
        {
            reproductorFinal.Stop();
        }

        if (canvasFinal != null)
        {
            canvasFinal.SetActive(false);
        }
    }

    public void Reiniciar()
    {
        if (!listo)
        {
            return;
        }

        experienciaIniciada = false;
        pasoDebug = 0;
        OcultarFinalPantalla();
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

        MostrarPistas();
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

    Color TinteDe(string nombre)
    {
        Color tinte;
        return tintes.TryGetValue(nombre, out tinte) ? tinte : Color.white;
    }

    void Tenir(string nombre, Color tinte)
    {
        tintes[nombre] = tinte;

        if (!calibrando && !destellos.ContainsKey(nombre))
        {
            editor.TenirSuperficie(nombre, tinte);
        }
    }

    void MostrarPistas()
    {
        if (!mostrarPistas)
        {
            return;
        }

        foreach (FotoMapping entrada in fotos)
        {
            if (entrada == null || string.IsNullOrWhiteSpace(entrada.nombreSuperficie))
            {
                continue;
            }

            Texture imagen = entrada.pista != null ? entrada.pista : entrada.foto;

            if (imagen == null)
            {
                continue;
            }

            ContenidoSuperficie contenido = new ContenidoSuperficie();
            contenido.nombreSuperficie = entrada.nombreSuperficie;
            contenido.imagen = imagen;
            Aplicar(contenido);
            Tenir(entrada.nombreSuperficie, new Color(1f, 1f, 1f, opacidadPista));
        }
    }

    void RestaurarSuperficie(string nombre)
    {
        editor.TenirSuperficie(nombre, TinteDe(nombre));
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
            Tenir(nombre, Color.white);
        }

        AplicarMascaras();

        if (fijasAlAbrirCaja)
        {
            return;
        }

        foreach (ContenidoSuperficie contenido in fijas)
        {
            Aplicar(contenido);
        }

        MostrarPistas();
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

            editor.TenirSuperficie(par.Key, TinteDe(par.Key));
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

        if (negro != null)
        {
            Destroy(negro);
        }

        if (texturaMascara != null)
        {
            Destroy(texturaMascara);
        }

        if (texturaVideoFinal != null)
        {
            texturaVideoFinal.Release();
            Destroy(texturaVideoFinal);
        }
    }
}
