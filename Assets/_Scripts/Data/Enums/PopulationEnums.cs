public enum SimulationTier : byte { Full, Puppet, Crowd }

public enum CrowdActivity : byte { StandStill, WalkToDestination, StandAtSpot, FollowShepherd }

public enum TierPromotionReason : byte { None, TookDamage, DealtDamage, HostileNearPlayer, ApproachingPlayerToTalk, PlayerOrder, ShopIsOpening }

public enum CameraAttentionReason : byte { PlayerAttacked, CaravanAttacked, TalkApproachArrived }

public enum ScheduleBlock : byte { None, Work, Eat, Sleep, Leisure, Travel }

public enum PopulationKind : byte { Filler, Hero, Story }

public enum HeroSlotState : byte { Empty, Occupied, MovingOut, WaitingForNewHousehold }
