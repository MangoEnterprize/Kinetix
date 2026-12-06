using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Collider))]
public class FinishCheckpoint : MonoBehaviour
{
    public enum FinishAction
    {
        LoadScene,
        ShowEndPanel,
        QuitApplication
    }

    [Header("Finish Behavior")]
    [SerializeField] private FinishAction finishAction = FinishAction.LoadScene;
    [SerializeField] private string targetSceneName = "MainMenu";
    [SerializeField] private GameObject endScreenPanel;
    [SerializeField] private bool unlockCursorOnFinish = true;

    [Header("Detection")]
    [SerializeField] private bool requireKineticMarbleController = true;
    [SerializeField] private float delayBeforeAction = 0.25f;

    private bool hasTriggered;

    private void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
            col.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasTriggered)
            return;

        KineticMarbleController marble = other.GetComponentInParent<KineticMarbleController>();
        if (requireKineticMarbleController && marble == null)
            return;

        hasTriggered = true;

        if (delayBeforeAction > 0f)
            Invoke(nameof(ExecuteFinish), delayBeforeAction);
        else
            ExecuteFinish();
    }

    private void ExecuteFinish()
    {
        if (unlockCursorOnFinish)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        switch (finishAction)
        {
            case FinishAction.LoadScene:
                if (!string.IsNullOrWhiteSpace(targetSceneName))
                    SceneManager.LoadScene(targetSceneName);
                break;

            case FinishAction.ShowEndPanel:
                if (endScreenPanel != null)
                    endScreenPanel.SetActive(true);
                Time.timeScale = 0f;
                break;

            case FinishAction.QuitApplication:
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                break;
        }
    }
}