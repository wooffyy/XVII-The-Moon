using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    public void PlayGame()
    {
        SceneManager.LoadSceneAsync(1);
    }
    public void ExitGame()
    {
        Application.Quit();

#if UNITY_EDITOR
        // Menghentikan Play Mode saat diuji langsung di Unity Editor
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}
