using System.Collections;
using UnityEngine;
// A trigger that queues tutorials when the player enters it
public class TutorialSpawn : MonoBehaviour
{
    [SerializeField] int[] collisionIDs; // which tutorials in UIManager's list to show

    bool shown;

    void OnTriggerEnter(Collider other)
    {
        if (shown || other is not CharacterController)
            return;

        shown = true;
        StartCoroutine(ShowTutorials());
    }

    IEnumerator ShowTutorials()
    {
        UIManager ui = UIManager.instance;

        ui.KeepTutorialPaused = true;

        foreach (int collisionID in collisionIDs)
        {
            ui.ShowTutorial(collisionID);

            // Wait until E dismisses the current tutorial
            yield return new WaitUntil(() => !ui.tutorialSlotPrefab.gameObject.activeSelf);
        }

        // All tutorials finished
        ui.KeepTutorialPaused = false;
        Time.timeScale = 1f;
    }
}
