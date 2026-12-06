using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuUI : MonoBehaviour
{
    [SerializeField] private string gameplaySceneName = "Menu";
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject controlsPanel;

    private void Awake()
    {
        SetControlsOpen(false);
    }

    public void OnPlayClicked()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(gameplaySceneName);
    }

    public void OnControlsClicked()
    {
        SetControlsOpen(true);
    }

    public void OnBackClicked()
    {
        SetControlsOpen(false);
    }

    private void SetControlsOpen(bool open)
    {
        if (controlsPanel != null) controlsPanel.SetActive(open);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(!open);
    }
}