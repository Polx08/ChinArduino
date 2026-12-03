using UnityEngine;
using System.IO.Ports;
using System;

public class ArduinoSerialManager : MonoBehaviour
{
    [Header("Serial")]
    [Tooltip("Puerto por defecto. Si se elige otro desde el panel, se recuerda en el build")]
    public string portName = "COM3";
    public int baudRate = 9600;

    [Header("Debug sin Arduino")]
    public bool forzarModoTeclado = false;

    [Header("Panel de puerto")]
    [Tooltip("Muestra u oculta el panel para elegir el puerto COM")]
    public KeyCode teclaPanel = KeyCode.F10;
    [Tooltip("Muestra el panel al iniciar si no se pudo abrir el puerto")]
    public bool mostrarPanelSiFalla = true;

    public bool ModoTeclado { get; private set; }
    public string PuertoActual { get { return portName; } }
    public bool Conectado { get { return serialPort != null && serialPort.IsOpen; } }

    public event Action<string> OnLineaRecibida;
    public event Action OnConectado;

    const string ClavePuerto = "arduino_puerto_com";

    SerialPort serialPort;
    bool mostrarPanel = false;
    string[] puertosDisponibles = new string[0];
    string ultimoError = "";
    GUIStyle estiloTexto;
    GUIStyle estiloBoton;
    Vector2 desplazamiento;

    void Start()
    {
        portName = PlayerPrefs.GetString(ClavePuerto, portName);

        if (forzarModoTeclado)
        {
            ModoTeclado = true;
            Debug.Log("Modo teclado forzado, no se intenta abrir el puerto serial.");
            return;
        }

        if (!Abrir(portName) && mostrarPanelSiFalla)
        {
            mostrarPanel = true;
            ActualizarLista();
        }
    }

    bool Abrir(string puerto)
    {
        CerrarPuerto();
        portName = puerto;

        try
        {
            serialPort = new SerialPort(portName, baudRate);
            serialPort.Open();
            serialPort.ReadTimeout = 25;
            ModoTeclado = false;
            ultimoError = "";
            Debug.Log("Arduino conectado en " + portName + ".");
            OnConectado?.Invoke();
            return true;
        }
        catch (Exception e)
        {
            serialPort = null;
            ModoTeclado = true;
            ultimoError = e.Message;
            Debug.LogWarning("No se pudo abrir " + portName + ", usando modo teclado: " + e.Message);
            return false;
        }
    }

    public void CambiarPuerto(string puerto)
    {
        forzarModoTeclado = false;

        if (Abrir(puerto))
        {
            PlayerPrefs.SetString(ClavePuerto, puerto);
            PlayerPrefs.Save();
        }
    }

    void ActualizarLista()
    {
        try
        {
            puertosDisponibles = SerialPort.GetPortNames();
            Array.Sort(puertosDisponibles);
        }
        catch (Exception e)
        {
            puertosDisponibles = new string[0];
            ultimoError = e.Message;
        }
    }

    void Update()
    {
        if (Input.GetKeyDown(teclaPanel))
        {
            mostrarPanel = !mostrarPanel;

            if (mostrarPanel)
            {
                ActualizarLista();
            }
        }

        if (ModoTeclado || serialPort == null || !serialPort.IsOpen)
        {
            return;
        }

        try
        {
            string dato = serialPort.ReadLine().Trim();
            OnLineaRecibida?.Invoke(dato);
        }
        catch (TimeoutException) { }
        catch (Exception e)
        {
            Debug.LogWarning("Se perdio la conexion con el Arduino en " + portName + ": " + e.Message);
            ultimoError = e.Message;
            CerrarPuerto();
            ModoTeclado = true;
        }
    }

    public void EnviarComando(string comando)
    {
        if (ModoTeclado)
        {
            Debug.Log("Modo teclado, comando no enviado: " + comando);
            return;
        }

        if (serialPort != null && serialPort.IsOpen)
        {
            try
            {
                serialPort.WriteLine(comando);
            }
            catch (Exception e)
            {
                Debug.LogWarning("No se pudo enviar comando: " + e.Message);
            }
        }
    }

    void OnGUI()
    {
        if (!mostrarPanel)
        {
            return;
        }

        if (estiloTexto == null)
        {
            estiloTexto = new GUIStyle(GUI.skin.label);
            estiloTexto.fontSize = 18;
            estiloTexto.wordWrap = true;
            estiloTexto.normal.textColor = Color.white;
            estiloBoton = new GUIStyle(GUI.skin.button);
            estiloBoton.fontSize = 18;
        }

        float ancho = 420f;
        float alto = 380f;
        Rect area = new Rect(Screen.width - ancho - 10f, 10f, ancho, alto);
        GUI.Box(area, "");
        GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 10f, ancho - 24f, alto - 20f));

        string estado;

        if (Conectado)
        {
            estado = "Arduino conectado en " + portName;
        }
        else if (forzarModoTeclado)
        {
            estado = "Modo teclado forzado (sin Arduino)";
        }
        else
        {
            estado = "Sin conexion en " + portName + " (modo teclado)";
        }

        GUILayout.Label("PUERTO DEL ARDUINO", estiloTexto);
        GUILayout.Label(estado, estiloTexto);

        if (!Conectado && !string.IsNullOrEmpty(ultimoError))
        {
            GUILayout.Label("Error: " + ultimoError, estiloTexto);
        }

        GUILayout.Space(6f);
        GUILayout.Label("Puertos disponibles:", estiloTexto);
        desplazamiento = GUILayout.BeginScrollView(desplazamiento, GUILayout.Height(150f));

        if (puertosDisponibles.Length == 0)
        {
            GUILayout.Label("No se encontro ningun puerto. Revisa el cable USB.", estiloTexto);
        }

        foreach (string puerto in puertosDisponibles)
        {
            string texto = puerto == portName && Conectado ? puerto + " (en uso)" : puerto;

            if (GUILayout.Button(texto, estiloBoton, GUILayout.Height(34f)))
            {
                CambiarPuerto(puerto);
            }
        }

        GUILayout.EndScrollView();
        GUILayout.BeginHorizontal();

        if (GUILayout.Button("Actualizar lista", estiloBoton, GUILayout.Height(34f)))
        {
            ActualizarLista();
        }

        if (GUILayout.Button("Cerrar [" + teclaPanel + "]", estiloBoton, GUILayout.Height(34f)))
        {
            mostrarPanel = false;
        }

        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    void OnDisable()
    {
        CerrarPuerto();
    }

    void OnApplicationQuit()
    {
        CerrarPuerto();
    }

    void CerrarPuerto()
    {
        if (serialPort != null)
        {
            try
            {
                if (serialPort.IsOpen)
                {
                    serialPort.Close();
                }
            }
            catch (Exception) { }
        }

        serialPort = null;
    }
}
