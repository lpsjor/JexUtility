using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEditor;

namespace Jex.Utility.Tests
{
    internal static class TaskTestExtensions
    {
        internal static IEnumerator Run(Func<Task> action)
        {
            return action().ToCoroutine();
        }

        internal static IEnumerator ToCoroutine(this Task task)
        {
            while (!task.IsCompleted)
            {
                EditorApplication.QueuePlayerLoopUpdate();
                yield return null;
            }

            task.GetAwaiter().GetResult();
        }
    }
}
