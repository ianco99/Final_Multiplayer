using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana.Chat;
using NetBanana.Chat.Events;
using Shooter.Architecture.Client;
using Shooter.View.Network;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Shooter.View.UI
{
    public sealed class ChatView : MonoBehaviour, INetworkView
    {
        private const int SORTING_ORDER = 20;
        private const float FONT_SIZE = 22f;
        private const int MAX_LINES = 8;
        private const int MAX_FILE_ROWS = 4;
        private const int NO_FRAME = -1;
        private const float FILE_ROW_HEIGHT = 1f / MAX_FILE_ROWS;
        private const int PLACEHOLDER_TEXTURE_SIZE = 2;
        private const string MP3_EXTENSION = ".mp3";
        private const string FILE_URI_PREFIX = "file:///";

        private static readonly string[] imageExtensions = new string[] { ".png", ".jpg", ".jpeg" };
        private static readonly Color fileRowColor = new Color(0f, 0f, 0f, 0.85f);

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private ChatFileUploader ChatFileUploader => ServiceProvider.Instance.GetService<ChatFileUploader>();
        private ChatFileStore ChatFileStore => ServiceProvider.Instance.GetService<ChatFileStore>();
        private ClientSession ClientSession => ServiceProvider.Instance.GetService<ClientSession>();

        private readonly List<string> lines = new List<string>();
        private readonly List<GameObject> fileRows = new List<GameObject>();
        private readonly StringBuilder logBuilder = new StringBuilder();
        private UIFactoryView uiFactory;
        private NetworkChat chat;
        private Canvas canvas;
        private TextMeshProUGUI logText;
        private TMP_InputField inputField;
        private TMP_InputField fileInputField;
        private RectTransform filesPanel;
        private RawImage previewImage;
        private AspectRatioFitter previewFitter;
        private Texture2D previewTexture;
        private AudioSource audioSource;
        private UnityWebRequest audioRequest;
        private InputAction openChatAction;
        private int lastSubmitFrame = NO_FRAME;

        public void Bind(uint networkID, object model)
        {
            chat = model as NetworkChat;
            uiFactory = new UIFactoryView();
            canvas = uiFactory.CreateCanvas("Chat", transform, SORTING_ORDER);
            Transform root = canvas.transform;

            RectTransform previewArea = uiFactory.CreateRect(root, "Preview Area", new Vector2(0.01f, 0.66f), new Vector2(0.35f, 0.9f));
            filesPanel = uiFactory.CreateRect(root, "Files", new Vector2(0.01f, 0.51f), new Vector2(0.35f, 0.65f));
            logText = uiFactory.CreateText(root, "Log", new Vector2(0.01f, 0.2f), new Vector2(0.35f, 0.5f), FONT_SIZE, TextAlignmentOptions.BottomLeft);
            inputField = uiFactory.CreateInputField(root, "Message", new Vector2(0.01f, 0.15f), new Vector2(0.35f, 0.19f), FONT_SIZE, "Press Enter to chat");
            fileInputField = uiFactory.CreateInputField(root, "File", new Vector2(0.01f, 0.1f), new Vector2(0.27f, 0.14f), FONT_SIZE, "File path to send");
            uiFactory.CreateButton(root, "Send file", new Vector2(0.275f, 0.1f), new Vector2(0.35f, 0.14f), FONT_SIZE, OnSendFileClicked);

            RectTransform previewRect = uiFactory.CreateRect(previewArea, "Preview", Vector2.zero, Vector2.one);
            previewImage = previewRect.gameObject.AddComponent<RawImage>();
            previewImage.raycastTarget = false;
            previewFitter = previewRect.gameObject.AddComponent<AspectRatioFitter>();
            previewFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            previewImage.gameObject.SetActive(false);
            audioSource = gameObject.AddComponent<AudioSource>();

            inputField.onSubmit.AddListener(OnMessageSubmitted);
            openChatAction = new InputAction("Open Chat", InputActionType.Button, "<Keyboard>/enter");
            openChatAction.AddBinding("<Keyboard>/t");
            openChatAction.Enable();

            EventBus.SubscribeOnlyMainThread<ChatMessagePublishedEvent>(OnChatMessagePublished);
            EventBus.SubscribeOnlyMainThread<ChatFilePublishedEvent>(OnChatFilePublished);
        }

        public void Unbind()
        {
            if (chat == null)
                return;

            EventBus.UnsubscribeOnlyMainThread<ChatMessagePublishedEvent>(OnChatMessagePublished);
            EventBus.UnsubscribeOnlyMainThread<ChatFilePublishedEvent>(OnChatFilePublished);
            inputField.onSubmit.RemoveListener(OnMessageSubmitted);
            openChatAction.Dispose();

            if (audioRequest != null)
                audioRequest.Dispose();

            if (previewTexture != null)
                Destroy(previewTexture);

            audioRequest = null;
            chat = null;
        }

        private void Update()
        {
            if (chat == null)
                return;

            UpdateAudioRequest();

            if (EventSystem.current == null)
                return;

            if (openChatAction.WasPressedThisFrame() && !uiFactory.IsTyping && lastSubmitFrame != Time.frameCount)
            {
                inputField.ActivateInputField();
                EventSystem.current.SetSelectedGameObject(inputField.gameObject);
            }
        }

        private void OnMessageSubmitted(string text)
        {
            string message = text.Trim();
            lastSubmitFrame = Time.frameCount;
            inputField.text = string.Empty;
            inputField.DeactivateInputField();
            uiFactory.ClearSelection();

            if (message.Length > 0)
                chat.Submit(message);
        }

        private void OnSendFileClicked()
        {
            string filePath = fileInputField.text.Trim().Trim('"');

            if (!File.Exists(filePath))
            {
                AddLine($"<i>File not found: {filePath}</i>");
                return;
            }

            string fileName = Path.GetFileName(filePath);

            if (ChatFileUploader.Upload(fileName, File.ReadAllBytes(filePath)))
                AddLine($"<i>Sending {fileName}...</i>");
            else
                AddLine($"<i>{fileName} is too large to send</i>");

            fileInputField.text = string.Empty;
        }

        private void OnChatMessagePublished(in ChatMessagePublishedEvent chatMessagePublishedEvent)
        {
            AddLine($"<b>{chatMessagePublishedEvent.senderName}</b>: {chatMessagePublishedEvent.text}");
        }

        private void OnChatFilePublished(in ChatFilePublishedEvent chatFilePublishedEvent)
        {
            AddLine($"<b>{chatFilePublishedEvent.senderName}</b> sent <u>{chatFilePublishedEvent.fileName}</u>");
            AddFileRow(chatFilePublishedEvent.senderClientID, chatFilePublishedEvent.transferID, chatFilePublishedEvent.senderName, chatFilePublishedEvent.fileName);

            if (IsImage(chatFilePublishedEvent.fileName))
                ShowImage(chatFilePublishedEvent.senderClientID, chatFilePublishedEvent.transferID);
        }

        private static bool IsImage(string fileName) => Array.IndexOf(imageExtensions, Path.GetExtension(fileName).ToLowerInvariant()) >= 0;

        private void AddFileRow(int senderClientID, int transferID, string senderName, string fileName)
        {
            if (fileRows.Count == MAX_FILE_ROWS)
            {
                Destroy(fileRows[0]);
                fileRows.RemoveAt(0);
            }

            RectTransform row = uiFactory.CreatePanel(filesPanel, fileName, Vector2.zero, Vector2.one, fileRowColor);
            TextMeshProUGUI label = uiFactory.CreateText(row, "Name", new Vector2(0f, 0f), new Vector2(0.55f, 1f), FONT_SIZE, TextAlignmentOptions.MidlineLeft);
            label.text = $"{senderName}: {fileName}";
            uiFactory.CreateButton(row, "Save", new Vector2(0.56f, 0.05f), new Vector2(0.77f, 0.95f), FONT_SIZE, () => SaveFile(senderClientID, transferID, fileName));

            if (Path.GetExtension(fileName).ToLowerInvariant() == MP3_EXTENSION)
                uiFactory.CreateButton(row, "Play", new Vector2(0.78f, 0.05f), new Vector2(1f, 0.95f), FONT_SIZE, () => PlayAudio(senderClientID, transferID, fileName));

            fileRows.Add(row.gameObject);

            for (int i = 0; i < fileRows.Count; i++)
            {
                RectTransform rowRect = fileRows[i].GetComponent<RectTransform>();
                float top = 1f - (fileRows.Count - 1 - i) * FILE_ROW_HEIGHT;
                rowRect.anchorMin = new Vector2(0f, top - FILE_ROW_HEIGHT);
                rowRect.anchorMax = new Vector2(1f, top);
            }
        }

        private void SaveFile(int senderClientID, int transferID, string fileName)
        {
            if (!ChatFileStore.TryGetData(senderClientID, transferID, out byte[] data))
                return;

            Directory.CreateDirectory(ClientSession.DownloadsFolder);
            string savePath = Path.Combine(ClientSession.DownloadsFolder, Path.GetFileName(fileName));
            File.WriteAllBytes(savePath, data);
            AddLine($"<i>Saved to {savePath}</i>");
        }

        private void ShowImage(int senderClientID, int transferID)
        {
            if (!ChatFileStore.TryGetData(senderClientID, transferID, out byte[] data))
                return;

            Texture2D texture = new Texture2D(PLACEHOLDER_TEXTURE_SIZE, PLACEHOLDER_TEXTURE_SIZE);

            if (!texture.LoadImage(data))
            {
                Destroy(texture);
                AddLine("<i>That image could not be decoded</i>");
                return;
            }

            if (previewTexture != null)
                Destroy(previewTexture);

            previewTexture = texture;
            previewFitter.aspectRatio = (float)previewTexture.width / previewTexture.height;
            previewImage.texture = previewTexture;
            previewImage.gameObject.SetActive(true);
        }

        private void PlayAudio(int senderClientID, int transferID, string fileName)
        {
            if (audioRequest != null || !ChatFileStore.TryGetData(senderClientID, transferID, out byte[] data))
                return;

            string audioPath = Path.Combine(Application.temporaryCachePath, $"{senderClientID}_{transferID}_{Path.GetFileName(fileName)}");
            File.WriteAllBytes(audioPath, data);
            audioRequest = UnityWebRequestMultimedia.GetAudioClip(FILE_URI_PREFIX + audioPath.Replace('\\', '/'), AudioType.MPEG);
            audioRequest.SendWebRequest();
        }

        private void UpdateAudioRequest()
        {
            if (audioRequest == null || !audioRequest.isDone)
                return;

            if (audioRequest.result == UnityWebRequest.Result.Success)
                audioSource.PlayOneShot(DownloadHandlerAudioClip.GetContent(audioRequest));
            else
                AddLine($"<i>Could not play the audio: {audioRequest.error}</i>");

            audioRequest.Dispose();
            audioRequest = null;
        }

        private void AddLine(string line)
        {
            lines.Add(line);

            while (lines.Count > MAX_LINES)
            {
                lines.RemoveAt(0);
            }

            logBuilder.Clear();

            for (int i = 0; i < lines.Count; i++)
            {
                logBuilder.AppendLine(lines[i]);
            }

            logText.text = logBuilder.ToString();
        }
    }
}
