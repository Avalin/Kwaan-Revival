"""Makes settings.json, the numbers the server plays by, from the game's own settings.

Input:  ../../Reference/Research/local-config-values.json and the fruit pictures in ../../Reference/KWAAN/Kwaan_Data/sharedassets1.assets.
Run it again only if one of those changes:  python -I -X utf8 make_settings.py
"""
import json
import os
import re
import struct

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, '..', '..', 'Reference')
OBJECTS = json.load(open(os.path.join(ROOT, 'Research', 'local-config-values.json'), encoding='utf8'))


def only(class_name):
    found = [o['data'] for o in OBJECTS.values() if o['class'] == class_name]
    assert len(found) == 1, class_name
    return found[0]


def target(pointer):
    return OBJECTS.get(str(pointer['ptr'][1]))


def number(value):
    value = round(value, 4)
    return int(value) if value == int(value) else value


def vector(value, offset=(0, 0, 0)):
    return [number(a + b) for a, b in zip(value, offset)]


def texture(path_id, file_name='sharedassets1.assets'):
    """Returns width, height and the pixels of a small texture, bottom row first."""
    data = open(os.path.join(ROOT, 'KWAAN', 'Kwaan_Data', file_name), 'rb').read()
    metadata_size, _, version, data_offset = struct.unpack_from('>4I', data, 0)
    assert version == 15
    position = data.index(b'\0', 20) + 1 + 4  # Unity's version and the platform
    has_types = data[position]
    position += 1
    type_count, = struct.unpack_from('<i', data, position)
    position += 4
    for _ in range(type_count):
        class_id, = struct.unpack_from('<i', data, position)
        position += 4 + (16 if class_id < 0 else 0) + 16
        assert not has_types
    object_count, = struct.unpack_from('<i', data, position)
    position += 4
    for _ in range(object_count):
        position = (position + 3) // 4 * 4
        this_id, start, size = struct.unpack_from('<qII', data, position)
        position += 16 + 4 + 2 + 2 + 1
        if this_id == path_id:
            break
    else:
        raise KeyError(path_id)
    raw = data[data_offset + start:data_offset + start + size]
    name_length, = struct.unpack_from('<i', raw, 0)
    header = (4 + name_length + 3) // 4 * 4
    width, height, _, kind = struct.unpack_from('<4i', raw, header)
    pixel_bytes, = struct.unpack_from('<i', raw, header + 56)
    pixels = raw[header + 60:header + 60 + pixel_bytes]
    order = {4: (0, 1, 2, 3), 5: (1, 2, 3, 0)}[kind]  # RGBA or ARGB
    return width, height, [tuple(pixels[i * 4 + o] for o in order) for i in range(width * height)]


config = only('AssetGameConfiguration')
game = only('AssetGameDefinition')
level = only('AssetLevelDefinition')

# ---------- Drawing colours: pixel type numbers by colour, from the game's BrikHelper ----------
COLOURS = {
    (79, 49, 0): 1, (110, 76, 59): 2, (138, 73, 63): 3, (165, 89, 77): 4, (199, 111, 98): 5,
    (21, 72, 130): 6, (5, 92, 198): 7, (55, 133, 228): 8, (70, 163, 250): 9, (166, 212, 255): 10,
    (62, 112, 18): 11, (80, 142, 44): 12, (94, 175, 42): 13, (113, 192, 91): 14, (157, 195, 91): 15,
    (188, 72, 46): 16, (226, 83, 47): 17, (246, 111, 34): 18, (251, 154, 29): 19, (255, 185, 15): 20,
    (133, 20, 121): 21, (163, 36, 149): 22, (195, 46, 178): 23, (233, 62, 214): 24, (236, 124, 224): 25,
    (68, 68, 68): 26,
}


def fruit(idea):
    """The picture says which cells to fill. Its red cell must lie on a branch, and all others must be free."""
    width, height, pixels = texture(idea['m_pattern']['ptr'][1])
    anchor, rows, area = None, [], []
    for y in range(height):
        row = []
        for x in range(width):
            *colour, alpha = pixels[y * width + x]
            row.append(COLOURS.get(tuple(colour), 0) if alpha == 255 else 0)
            if alpha == 255:
                assert tuple(colour) not in ((0, 255, 0), (0, 0, 0)), 'the game knows these, but uses them nowhere'
                if tuple(colour) == (255, 0, 0):
                    anchor = (x, y)
                else:
                    area.append((x, y))
        rows.append(row)
    return {
        'id': idea['m_id'], 'name': idea['m_editorName'], 'cost': idea['m_cost'], 'item': idea['m_itemSpawnId'],
        'minInterval': idea['m_spawnIntervalMin'], 'maxInterval': idea['m_spawnIntervalMax'],
        'anchorX': anchor[0], 'anchorY': anchor[1],
        'area': [x + y * width for x, y in area],
        'cells': [[x + y * width, rows[y][x]] for y in range(height) for x in range(width) if rows[y][x]],
    }


# ---------- Creatures ----------
def bits(mask):
    names = {'Ground': 1, 'Underground': 2, 'Underwater': 4, 'Tree': 8}
    return names[mask] if isinstance(mask, str) else mask & 15


ACTIONS = {
    'AssetActionActivate': 'BreakBlocks', 'AssetActionAffectHealth': 'AddHealth', 'AssetActionChildrenPrefab': None,
    'AssetActionCollectCritObject': 'CollectStones', 'AssetActionEatCrit': 'EatCreatures', 'AssetActionEatDirt': 'EatDirt',
    'AssetActionEmote': 'Emote', 'AssetActionFail': 'WrongPlace', 'AssetActionGrowth': 'Grow',
    'AssetActionItemTransformCrit': 'TransformWithItem', 'AssetActionKill': None, 'AssetActionLoot': 'Loot',
    'AssetActionMove': 'Move', 'AssetActionOokable': None, 'AssetActionReactToItem': 'React',
    'AssetActionReproductionRate': 'Reproduction', 'AssetActionSleep': 'Sleep',
}


def behaviour(instance):
    asset = target(instance['m_actionAssets'])
    kind = ACTIONS[asset['class']]
    if kind is None:
        return None  # Runs in the game only.
    d = asset['data']
    result = {'kind': kind, 'places': bits(instance['m_ZoneActionEffect'])}
    if 'm_tickFrequency' in d:
        result['interval'] = number(d['m_tickFrequency'])
    if kind == 'Move':
        result['area'] = {'Ground': 'Ground', 'UnderWater': 'Water', 'Upper': 'Air'}[d['m_moveZone']]
    elif kind == 'Loot':
        result |= {
            'state': d['m_stateName'], 'chance': number(d['m_successProbability']), 'maximumPerPhase': d['m_maxPerFaaz'],
            'delay': number(d['m_spawnTime']), 'offsetX': number(d['m_spawnOffset'][0]), 'offsetY': number(d['m_spawnOffset'][1]),
            'loot': [{'id': l['m_referenceId'], 'weight': l['m_weightProportion'], 'pixel': l['m_type'] == 'Brik'} for l in d['m_loots']],
        }
        assert {l['m_type'] for l in d['m_loots']} <= {'Item', 'Brik'}
    elif kind == 'React':
        result |= {
            'reaction': d['m_reaction'], 'items': d['m_items'],
            'itemInReturn': d['m_itemInReturn'], 'returnChance': number(d['m_itemInReturnProbability']),
            'itemDropped': d['m_itemDrop'], 'dropChance': number(d['m_itemDropProbability']), 'delay': number(d['m_time']),
        }
    elif kind == 'TransformWithItem':
        result |= {'items': d['m_items'], 'creature': d['m_newCritId']}
    elif kind == 'Grow':
        result['phases'] = d['m_faazToGrowth']
    elif kind == 'EatCreatures':
        result |= {'prey': d['m_preysId'], 'range': d['m_range'], 'creature': d['m_transformCritID'], 'amount': d['m_transformCritNumber']}
    elif kind == 'EatDirt':
        result |= {'maximumPerPhase': d['m_maxEat'], 'amount': d['m_numberEatenOnce'], 'healthLoss': d['m_healthLoss']}
    elif kind == 'AddHealth':
        result['amount'] = d['m_amount']
    elif kind == 'Reproduction':
        result['amount'] = d['m_modifier']
    return result


def creature(c):
    recipe = [i for i in c['m_recipeItemsId'] if i > 0]
    return {
        'id': c['m_id'], 'name': c['m_editorName'], 'onTree': c['m_attachment'] != 'None', 'flies': not c['m_useGravity'],
        'canBeSummoned': c['m_type'] == 'Summonable' and bool(recipe), 'isConfigured': c['m_type'] != 'NotConfigured',
        'life': c['m_faazLifeTime'], 'recipe': recipe, 'prey': c['m_preysId'],
        'behaviours': [b for b in map(behaviour, c['m_critInstanceDatas']) if b],
        'isUnique': c['m_isUnique'],
        'sleep': [[int(str(s['m_phase'])[-1]) if str(s['m_phase'])[-1].isdigit() else 0, number(s['m_percentage'])] for s in c['m_sleepInstances']],
        'birthPercent': number(c['m_birthPercentage']), 'relative': c['m_relationShipId'],
        'ritualHeight': c['m_ritualKwaanHeightMin'], 'ritualMinimum': c['m_ritualRangeMin'], 'ritualMaximum': c['m_ritualRangeMax'],
    }


# ---------- What characters do when you use them ----------
def interaction(asset):
    d = asset['data']
    kind = asset['class'][len('AssetInteraction'):]
    result = {'kind': kind}
    if kind == 'Shop':
        result |= {'count': d['m_numberToSold'], 'goods': [goods(i) for i in d['m_manualGivenItems']]}
    elif kind == 'PawnShop':
        result |= {'count': d['m_numberToSold'], 'goods': [goods(i) for i in d['items']]}
    elif kind == 'Trade':
        result |= {'wanted': d['m_manualWantedItemsId'], 'given': d['m_manualGivenItemsId']}
    elif kind == 'Craft':
        result |= {'recipes': [{'items': c['m_requiredItems'], 'result': c['m_givenItem']} for c in d['m_crafts']], 'badItem': d['m_badItemId']}
    elif kind == 'TradePixel':
        result |= {'given': d['m_pixelItemIds'], 'sellPrice': d['m_soldPrice'], 'buyPrice': d['m_buyPrice']}
    elif kind == 'BuyDancer':
        result['buyPrice'] = d['m_cost']
    elif kind == 'GiveItem':
        result['given'] = [d['m_itemId']]
    elif kind == 'Quest':
        result['quests'] = d['m_quests']
    elif kind == 'QuantumObject':
        result |= {'paths': d['m_dataPathIdReal'], 'decoyPaths': d['m_dataPathIdDecoy'], 'count': d['m_objectNumberMax']}
    return result


def goods(i):
    return {'item': i['m_itemId'], 'price': i['m_price'], 'weight': i['m_weight']}


interactions = {k: interaction(o) for k, o in OBJECTS.items() if o['class'].startswith('AssetInteraction')}


def scenarios():
    for scenario in only('AssetScenarioDefinition')['m_scenarioDatas']:
        mystery = int(re.fullmatch(r'SCENARIO_DATA_NPC\d+_MYSTERY(\d+)', scenario['m_key'])[1])
        for pattern in scenario['m_scenarioPatternDatas']:
            words = json.loads(pattern['m_serializedJSON'])
            assert words[0] == 'ConditionGroup' and words.count('ConditionGroup') == 1
            quests = [int(words[i + 1]) for i, w in enumerate(words) if w == 'ConditionQuest']
            assert len(quests) == int(words[2])
            found = pattern['m_interaction']['ptr'][1]
            yield {'npc': scenario['m_npcId'], 'mystery': mystery, 'all': words[1] == 'And', 'quests': quests, 'interaction': str(found) if found else None}


# ---------- Quests ----------
def quest(q):
    return {
        'id': q['m_id'], 'minutes': q['m_time'], 'kind': q['m_type'], 'quantity': q['m_quantity'], 'parameters': q['m_params'],
        'rewards': [{'kind': r['m_type'], 'value': r['m_value'], 'weight': r['m_weight']} for r in (target(q['m_rewards']) or {'data': {'m_rewards': []}})['data']['m_rewards']],
        'minLevel': q['m_levelMin'], 'maxLevel': q['m_levelMax'], 'takesItems': q['m_itemIdToConsumeAtEnd'],
    }


def mystery(m):
    return {
        'id': m['m_id'], 'name': m['m_name'], 'quests': [target(q)['data']['m_id'] for q in m['m_quests']],
        'spawn': vector(m['m_spawnPlayer']) if m['m_alternativeSpawnPlayer'] else None,
    }


# ---------- The level ----------
def zone(z):
    x, y, width, height = z['m_zone']
    ux, uy, upper_width, upper_height = z['m_upperZone']
    return {
        'id': z['m_id'], 'kind': z['m_type'], 'x': number(x), 'y': number(y), 'width': number(width), 'height': number(height),
        'upper': [number(v) for v in (x + ux, y + uy, upper_width, upper_height)], 'block': z['m_physicBlock'],
    }


def places(field):
    for pointer in level['m_spawnDefinitions']:
        area = target(pointer)['data']
        for item in area[field]:
            yield area['m_position'], item


def groups(field):
    for offset, group in places(field):
        base = vector(group['m_position'], offset)
        yield [{'position': vector(e['m_position'], base), 'big': e['m_size'] == 'Big'} for e in group['m_elements']]


def collectables():
    result = {}
    for offset, by_taaz in places('m_spawnByTaaz'):
        result.setdefault(by_taaz['m_taazId'], []).extend(
            {'position': vector(c['m_position'], offset), 'construction': c['m_requiredConstruct']} for c in by_taaz['m_collectableSpawns'])
    return result


# Which item a trigger takes is stored in the game's scene parts (TriggerGiveItem), not in its settings.
TRIGGER_ITEMS = {0: 52, 1: 54, 2: 13, 4: 66, 6: 109, 7: 110, 8: 111, 9: 112, 10: 113}

settings = {
    'maximumMaana': config['m_maximumMaana'],
    'maanaPlaces': config['m_maanaSpawnNumber'], 'paashPlaces': config['m_paashSpawnNumber'], 'pixelPlaces': config['m_brikSpawnNumber'],
    'treasures': config['m_treasureSpawnNumber'], 'spiders': config['m_spiderSpawnNumber'], 'spiderId': config['m_spiderId'],
    'stones': config['m_numberStone'], 'meditationSpots': config['m_meditationSpot'], 'meditationTime': config['m_meditationTimeForZazen'],
    'flowerLife': config['m_flowerLifetime'], 'diseaseProbability': config['m_diseaseProbability'],
    'bloomPrice': config['m_bloomFlowerPrice'], 'summonPrice': config['m_critSummonPrice'],
    'erasePrice': config['m_eraseKwaanBrikCost'], 'branchPrice': config['m_branchKwaanBrikCost'], 'flowerPrice': config['m_flowerBrikCost'],
    'ritualSlots': [config['m_ritualSlotCountLevel%d' % i] for i in (1, 2, 3, 4)],
    'pollutionPerLevel': config['m_pollutionStackPerLevel'], 'maximumPollution': config['m_maxPollutionLevel'],
    'maximumItems': config['m_maxItemPerPollutionLevel'],
    'xpByLevel': target(config['m_levelTable'])['data']['m_xpByLevel'],
    'dailyDeeds': [target(q)['data']['m_id'] for q in config['m_dailyDeeds']],
    'priorityMysteries': [target(m)['data']['m_id'] for m in config['m_priorityMysteries']],
    'commonBehaviours': [b for b in map(behaviour, config['commonCritInstanceDatas']) if b],

    'items': [{'id': i['m_id'], 'name': i['m_editorName'], 'kind': i['m_type'], 'life': i['m_lifeTime'], 'price': i['m_defaultPrice'],
               'creature': i['m_linkedCritId'], 'creatureCount': i['m_linkedCritCount'], 'creatureDelay': number(i['m_linkedCritDelay'])} for i in game['m_items']],
    'fruits': [fruit(i) for i in game['m_ideas']],
    'creatures': [creature(c) for c in game['m_crits']],
    'skills': [{'id': s['m_id'], 'creature': s['m_critId'], 'parent': s['m_parentSkillId'], 'price': s['m_xpCost']} for s in game['m_skills']],
    'addons': [{'id': a['m_id'], 'name': a['m_editorName'], 'levels': [[[c['m_itemType'], c['m_quantity']] for c in g['m_upgradeCosts']] for g in a['m_upgradeCost']]} for a in game['m_addons']],
    'hats': [{'id': h['m_id'], 'level': h['m_level'], 'price': h['m_spCost']} for h in game['m_customizations']],
    'gifts': [{'id': g['m_id'], 'name': g['m_editorName'], 'weight': number(g['m_probability']), 'kind': g['m_type'], 'value': g['m_value'],
               'place': g['m_category']} for g in game['m_markerGifts']],

    'npcs': [{'id': n['m_id'], 'name': n['m_editorName'], 'interaction': str(n['m_defaultInteraction']['ptr'][1]) if target(n['m_defaultInteraction']) else None} for n in game['m_npcs']],
    'interactions': interactions,
    'scenarios': list(scenarios()),
    'taaz': [{'id': t['m_id'], 'name': t['m_editorName'].strip(), 'minHeight': t['m_kwaanLevelMin'], 'mystery': target(t['m_mystery'])['data']['m_id'],
              'npcs': {n['m_id']: str(n['m_interaction']['ptr'][1]) for n in t['m_defaultNpcs'] if target(n['m_interaction'])}}
             for t in sorted((target(p)['data'] for p in config['m_taaz']), key=lambda t: t['m_id'])],
    'mysteries': [mystery(o['data']) for o in OBJECTS.values() if o['class'] == 'DataMystery'],
    'quests': [quest(o['data']) for o in OBJECTS.values() if o['class'] == 'DataQuest'],

    'playerSpawn': vector(level['m_spawnPlayer']), 'treeSpawn': vector(level['m_spawnKwaan']),
    'zones': [zone(z) for z in level['m_interactiveZones']],
    'doors': [{'id': t['m_id'], 'name': t['m_name'], 'position': vector(t['m_position']), 'cutscene': t['m_cutscene'],
               'item': t['m_requiredItem'], 'takesItem': bool(t['m_consumeItem']), 'level': t['m_requiredLevel']} for t in level['m_teleporters']],
    'respawns': [{'id': r['m_id'], 'position': vector(r['m_position'])} for r in level['m_playerRespawns']],
    'movingObjects': [{'id': m['m_id'], 'start': vector(m['m_startPoint']), 'end': vector(m['m_endPoint']), 'speed': number(m['m_speed']), 'wait': number(m['m_waitTime'])} for m in level['m_movingObjects']],
    'constructions': [{'id': u['m_id'], 'name': u['m_editorName'], 'position': vector(u['m_position']), 'costs': [[c['m_itemType'], c['m_quantity']] for c in u['m_upgradeCost']],
                       'door': u['m_unlockTeleporter'], 'resetsDaily': bool(u['m_resetAtEndOfDay']), 'taaz': u['m_enabledTaaz']} for u in level['m_upgrades']],
    'meditationPlaces': [{'id': m['m_id'], 'position': vector(m['m_position'])} for m in level['m_meditationZones']],
    'triggers': [{'id': t['m_id'], 'name': t['m_editorName'], 'position': vector(t['m_position']), 'triggerAfter': number(t['m_timerAutoTrigger']), 'untriggerAfter': number(t['m_timerAutoUntrigger']),
                  'item': TRIGGER_ITEMS.get(t['m_id'], 0), 'activators': t['m_activatorIDs'], 'endsWithActivators': bool(t['m_deactivateWithActivators']), 'taaz': t['m_enabledTaaz']} for t in level['m_triggers']],
    'maana': list(groups('m_maanaSpawns')),
    'paash': list(groups('m_paashSpawns')),
    'treasurePlaces': [vector(t['m_position'], offset) for offset, t in places('m_treasureSpawns')],
    'pixels': [vector(b['m_position'], offset) for offset, b in places('m_brikSpawns')],
    'itemPlaces': [{'position': vector(i['m_position'], offset), 'item': i['m_itemId'], 'timer': number(i['m_timer'])} for offset, i in places('m_itemSpawns')],
    'collectables': collectables(),
}

if __name__ == '__main__':
    text = '{\n' + ',\n'.join('%s: %s' % (json.dumps(k), ('[\n  ' + ',\n  '.join(json.dumps(i, ensure_ascii=False) for i in v) + '\n]')
                              if isinstance(v, list) and v and isinstance(v[0], (dict, list)) else json.dumps(v, ensure_ascii=False)) for k, v in settings.items()) + '\n}\n'
    with open(os.path.join(HERE, 'settings.json'), 'w', encoding='utf8', newline='\n') as output:
        output.write(text)
    print({k: len(v) for k, v in settings.items() if isinstance(v, (list, dict))}, len(text))
