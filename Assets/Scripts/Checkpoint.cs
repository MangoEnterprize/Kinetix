using UnityEngine;

/// <summary>
/// Trigger volume. Its blue (forward) axis becomes the course heading,
/// so rotated checkpoints are also how you turn the track.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class Checkpoint : MonoBehaviour
{
    [SerializeField] private Vector3 spawnOffset = new Vector3(0f, 0.6f, 0f);

    private void Reset()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(8f, 4f, 1f);
        box.center = new Vector3(0f, 2f, 0f);
    }

    private void OnTriggerEnter(Collider other)
    {
        KineticMarbleController marble = other.GetComponentInParent<KineticMarbleController>();
        if (marble != null)
            marble.SetCheckpoint(transform.TransformPoint(spawnOffset), transform.forward);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Vector3 spawn = transform.TransformPoint(spawnOffset);
        Gizmos.DrawWireSphere(spawn, 0.5f);
        Gizmos.DrawRay(spawn, transform.forward * 2f);
    }
}
