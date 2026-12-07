// Copyright (c) 2026 Niduus. All rights reserved.
using ChaosSpells.Cards;
using CommunityToolkit.Mvvm.Input;
using CsCardCrafter.Core.Text;

namespace CsCardCrafter.App.ViewModels;

/// <summary>
/// The Tower tab (game v0.8.173, Niduus 2026-12-01): every card has a Tower version that inherits the PvP card and
/// overrides what the Tower changes (numbers, costs, text, copy limit, banned, and when needed its effects). Here the
/// designer sees it, edits it, re-forges it from the PvP card with the Tower scale, and has its text written
/// automatically. While "Edit the Tower version" is on, the Effects tab edits the Tower effects as blocks and the face
/// shows the Tower version. Anything edited here marks the side Edited, so the game's forge leaves it as it is.
/// </summary>
public sealed partial class MainViewModel
{
	bool _editingTower;

	/// <summary>The effects the Effects tab edits: the Tower side's while editing the Tower version, else the card's.</summary>
	List<CardEffect> EffectList => _editingTower && Card?.Tower?.Effects is { } tower ? tower : Card.Effects;

	/// <summary>On: the Effects tab and the face show the Tower version.</summary>
	public bool EditingTower
	{
		get => _editingTower;
		set
		{
			if ( value == _editingTower || Card is null )
				return;
			if ( value )
			{
				Card.Tower ??= TowerForge.Fork( Card ) ?? new TowerSide();
				Card.Tower.Effects ??= TowerSide.CopyEffects( Card.Effects );
			}
			_editingTower = value;
			RebuildEffects();
			OnPropertyChanged();
			TowerFieldsChanged();
			Revision++;
			Status = value ? "Editing the Tower version: the Effects tab and the face show it." : "Editing the PvP card.";
		}
	}

	/// <summary>Leaves Tower editing without touching the card (a card was opened or started).</summary>
	void ResetTowerEditing()
	{
		_editingTower = false;
		OnPropertyChanged( nameof( EditingTower ) );
		TowerFieldsChanged();
	}

	void RebuildEffects()
	{
		_loading = true;
		Effects.Clear();
		foreach ( var effect in EffectList )
			Effects.Add( new EffectViewModel( this, effect ) );
		_loading = false;
		Renumber();
	}

	/// <summary>The card the face shows: the Tower version while editing it.</summary>
	public CardDefinition ShownCard
	{
		get
		{
			if ( Card is null || !_editingTower )
				return Card;
			Card.ForgetTowerVersion();
			return Card.TowerVersion();
		}
	}

	/// <summary>On: the Tower text is written from the Tower effects on every Tower change.</summary>
	public bool TowerAutoText
	{
		get => _towerAutoText;
		set
		{
			if ( value == _towerAutoText ) return;
			_towerAutoText = value;
			OnPropertyChanged();
			if ( value ) TowerEdited();
		}
	}
	bool _towerAutoText;

	public bool HasTowerSide => Card?.Tower is not null;

	public bool TowerBanned
	{
		get => Card?.Tower?.Banned ?? false;
		set => EditTower( s => s.Banned = value );
	}

	/// <summary>The Tower copy limit, 1 to 3; 0 keeps the PvP limit.</summary>
	public int TowerMaxCopies
	{
		get => Card?.Tower?.MaxCopies ?? 0;
		set => EditTower( s => s.MaxCopies = Math.Clamp( value, 0, 3 ) );
	}

	/// <summary>The Tower Combat value; empty keeps the PvP one.</summary>
	public string TowerCombat
	{
		get => Card?.Tower?.Combat ?? "";
		set => EditTower( s => s.Combat = string.IsNullOrWhiteSpace( value ) ? null : value.Trim() );
	}

	public string TowerNotes
	{
		get => Card?.Tower?.Notes ?? "";
		set => EditTower( s => s.Notes = value ?? "" );
	}

	/// <summary>The Tower card text; empty keeps the PvP text. Typing here turns the automatic Tower text off.</summary>
	public string TowerDescription
	{
		get => Card?.Tower?.Description ?? "";
		set
		{
			if ( value == TowerDescription ) return;
			if ( !_loading ) { _towerAutoText = false; OnPropertyChanged( nameof( TowerAutoText ) ); }
			EditTower( s => s.Description = string.IsNullOrWhiteSpace( value ) ? null : value );
		}
	}

	/// <summary>Hand-made: the game's forge leaves this side as it is.</summary>
	public bool TowerHandMade
	{
		get => Card?.Tower?.Edited ?? false;
		set => EditTower( s => s.Edited = value, markEdited: false );
	}

	/// <summary>One line on what the Tower version changes.</summary>
	public string TowerSummary
	{
		get
		{
			if ( Card?.Tower is not { } side || !side.ChangesAnything )
				return "The Tower version is the same as the PvP card.";
			if ( side.Banned )
				return "Banned in the Tower: it can't go in a Tower deck, picks or shops.";
			var parts = new List<string>();
			if ( side.MaxCopies > 0 ) parts.Add( $"copy limit {side.MaxCopies}" );
			if ( side.Costs is not null ) parts.Add( "costs" );
			if ( side.Combat is not null ) parts.Add( $"Combat {side.Combat}" );
			if ( side.KeywordParams is not null ) parts.Add( "keyword values" );
			if ( side.Effects is not null ) parts.Add( "effects" );
			if ( side.Description is not null ) parts.Add( "text" );
			var upgrades = TowerForge.MaxUpgrades( ShownTower() );
			return $"The Tower changes: {string.Join( ", ", parts )}. Upgrades on a run: {upgrades}. One hit is capped at {TowerForge.HitCap( ShownTower() )}."
				+ (side.Edited ? " Hand-made: the game's forge leaves it as it is." : " Forged: the game may forge it again when the PvP card changes.");
		}
	}

	CardDefinition ShownTower()
	{
		Card.ForgetTowerVersion();
		return Card.TowerVersion();
	}

	void EditTower( Action<TowerSide> edit, bool markEdited = true )
	{
		if ( _loading || Card is null )
			return;
		Card.Tower ??= new TowerSide();
		edit( Card.Tower );
		if ( markEdited )
			Card.Tower.Edited = true;
		TowerEdited();
	}

	/// <summary>After a Tower edit: the Tower text (automatic), the face, the checks.</summary>
	void TowerEdited()
	{
		if ( Card?.Tower is { } side && _towerAutoText && (side.Effects is not null || side.Description is not null) )
			side.Description = CardWriter.Description( ShownTower() );
		TowerFieldsChanged();
		CardChanged();
	}

	void TowerFieldsChanged()
	{
		foreach ( var name in new[] { nameof( HasTowerSide ), nameof( TowerBanned ), nameof( TowerMaxCopies ), nameof( TowerCombat ), nameof( TowerNotes ),
			nameof( TowerDescription ), nameof( TowerHandMade ), nameof( TowerSummary ), nameof( ShownCard ) } )
			OnPropertyChanged( name );
	}

	/// <summary>
	/// Forges the Tower side again from the PvP card, as the game does: Tower numbers (damage x1.5/100, HP /100, boons
	/// as %), HP costs scaled, the card's own words with the new numbers. A hand-made side is replaced.
	/// </summary>
	[RelayCommand]
	void ReforgeTower()
	{
		if ( Card is null )
			return;
		Card.Tower = null;
		Card.Tower = TowerForge.Fork( Card );
		if ( _editingTower )
		{
			Card.Tower ??= new TowerSide();
			Card.Tower.Effects ??= TowerSide.CopyEffects( Card.Effects );
			RebuildEffects();
		}
		TowerFieldsChanged();
		CardChanged();
		Status = Card.Tower is null ? "Forged: the Tower version is the same as the PvP card." : "Forged the Tower version from the PvP card.";
	}

	/// <summary>Writes the Tower effects' text from their blocks, and the Tower card text from them.</summary>
	[RelayCommand]
	void WriteTowerText()
	{
		if ( Card is null )
			return;
		Card.Tower ??= new TowerSide();
		Card.Tower.Effects ??= TowerSide.CopyEffects( Card.Effects );
		var tower = ShownTower();
		CardWriter.Apply( tower );
		Card.Tower.Description = tower.Description;
		Card.Tower.Edited = true;
		foreach ( var e in Effects )
			e.Text = e.Effect.Text;
		TowerFieldsChanged();
		CardChanged();
		Status = "Tower text written from the Tower effects.";
	}

	/// <summary>Drops the Tower side: the card plays in the Tower exactly as in PvP.</summary>
	[RelayCommand]
	void SameAsPvp()
	{
		if ( Card is null )
			return;
		Card.Tower = null;
		if ( _editingTower )
		{
			_editingTower = false;
			OnPropertyChanged( nameof( EditingTower ) );
			RebuildEffects();
		}
		TowerFieldsChanged();
		CardChanged();
		Status = "The Tower version is now the same as the PvP card.";
	}
}
