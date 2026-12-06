using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Failsafe.Scripts.SceneLoader
{
    public class SceneLoader : ISceneLoader
    {
        public AsyncOperation PreloadScene(string sceneName)
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);
            if (operation == null)
                throw new System.InvalidOperationException($"Cannot load scene '{sceneName}'.");

            operation.allowSceneActivation = false;
            return operation;
        }

        public UniTask LoadSceneAsync(string sceneName)
        {
            return SceneManager.LoadSceneAsync(sceneName).ToUniTask();
        }

        public UniTask LoadSceneAsync(string sceneName, LoadSceneParameters parameters)
        {
            return SceneManager.LoadSceneAsync(sceneName, parameters).ToUniTask();
        }
    }
}
