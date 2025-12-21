using StarterAssets;
using Unity.Netcode;
using UnityEngine;

namespace CozyMenu
{
	/// <summary>
	/// Minimal animation parameter sync for StarterAssets ThirdPersonController.
	/// Needed because remote players have ThirdPersonController disabled, so their Animator params won't update.
	/// Owner writes params; everyone else reads and applies.
	/// </summary>
	public sealed class CozyNetAnimatorSync : NetworkBehaviour
	{
		private readonly NetworkVariable<float> _speed = new NetworkVariable<float>(0f,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Owner);

		private readonly NetworkVariable<float> _motionSpeed = new NetworkVariable<float>(0f,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Owner);

		private readonly NetworkVariable<bool> _grounded = new NetworkVariable<bool>(true,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Owner);

		private readonly NetworkVariable<bool> _jump = new NetworkVariable<bool>(false,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Owner);

		private readonly NetworkVariable<bool> _freeFall = new NetworkVariable<bool>(false,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Owner);

		// Triggers don't replicate well as bools; use an incrementing sequence.
		private readonly NetworkVariable<int> _throwSeq = new NetworkVariable<int>(0,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Owner);

		private Animator _anim;
		private CharacterController _cc;
		private int _animIDSpeed;
		private int _animIDGrounded;
		private int _animIDJump;
		private int _animIDFreeFall;
		private int _animIDMotionSpeed;
		private int _animIDThrow;
		private bool _hasAnimator;
		private int _lastThrowSeq;

		public void NotifyThrowTriggered()
		{
			if (!IsSpawned || !IsOwner) return;
			_throwSeq.Value = _throwSeq.Value + 1;
		}

		public override void OnNetworkSpawn()
		{
			_anim = GetComponentInChildren<Animator>(true);
			_cc = GetComponentInChildren<CharacterController>(true);
			_hasAnimator = _anim != null;

			_animIDSpeed = Animator.StringToHash("Speed");
			_animIDGrounded = Animator.StringToHash("Grounded");
			_animIDJump = Animator.StringToHash("Jump");
			_animIDFreeFall = Animator.StringToHash("FreeFall");
			_animIDMotionSpeed = Animator.StringToHash("MotionSpeed");
			// Use the same trigger name as PlayerThrow if present.
			try
			{
				var thrower = GetComponentInChildren<PlayerThrow>(true);
				var triggerName = (thrower != null && !string.IsNullOrEmpty(thrower.throwTriggerName))
					? thrower.throwTriggerName
					: "Throw";
				_animIDThrow = Animator.StringToHash(triggerName);
			}
			catch
			{
				_animIDThrow = Animator.StringToHash("Throw");
			}

			_lastThrowSeq = _throwSeq.Value;

			ApplyToAnimator();
		}

		private void Update()
		{
			if (!IsSpawned) return;
			if (!_hasAnimator) return;

			if (IsOwner)
			{
				// Read values the local controller is already driving.
				// We prefer reading from Animator to match your exact controller setup.
				_speed.Value = _anim.GetFloat(_animIDSpeed);
				_motionSpeed.Value = _anim.GetFloat(_animIDMotionSpeed);
				_grounded.Value = _anim.GetBool(_animIDGrounded);
				_jump.Value = _anim.GetBool(_animIDJump);
				_freeFall.Value = _anim.GetBool(_animIDFreeFall);
			}
			else
			{
				ApplyToAnimator();
				if (_throwSeq.Value != _lastThrowSeq)
				{
					_lastThrowSeq = _throwSeq.Value;
					try { _anim.SetTrigger(_animIDThrow); } catch { /* ignore */ }
				}
			}
		}

		private void ApplyToAnimator()
		{
			if (!_hasAnimator) return;

			_anim.SetFloat(_animIDSpeed, _speed.Value);
			_anim.SetFloat(_animIDMotionSpeed, _motionSpeed.Value);
			_anim.SetBool(_animIDGrounded, _grounded.Value);
			_anim.SetBool(_animIDJump, _jump.Value);
			_anim.SetBool(_animIDFreeFall, _freeFall.Value);
		}
	}
}
