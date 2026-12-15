/**
 * 董事会：赛季目标与评价。
 *
 * 目标按俱乐部强度给出，赛季结束按最终排名判定：
 * - 达成 → 追加转会预算
 * - 未达成但没到解雇线 → 继续执教，预算不追加
 * - 跌破解雇线 → 下课
 */

export interface BoardEvaluation {
  /** 赛季目标 */
  target: string;
  passed: boolean;
  sacked: boolean;
  /** 达成后追加的转会预算（百万欧元） */
  reward: number;
  comment: string;
}

function evaluate(
  target: string,
  passed: boolean,
  sacked: boolean,
  reward: number,
  passComment: string,
  failComment: string,
  sackComment: string,
): BoardEvaluation {
  return {
    target,
    passed,
    sacked,
    reward: passed ? reward : 0,
    comment: passed ? passComment : sacked ? sackComment : failComment,
  };
}

export function evaluateBoard(strength: number, position: number): BoardEvaluation {
  if (strength >= 86) {
    if (position === 1) {
      return evaluate('夺冠', true, false, 50, '冠军。董事会没有任何不满。', '', '');
    }
    if (position <= 4) {
      return evaluate('夺冠', false, false, 50, '', '没拿到冠军，但欧冠资格保住了帅位。', '');
    }
    return evaluate(
      '夺冠',
      false,
      position > 6,
      50,
      '',
      '',
      '以这套阵容只拿到这个名次，董事会决定换帅。',
    );
  }

  if (strength >= 80) {
    if (position <= 4) return evaluate('前四（欧冠资格）', true, false, 40, '欧冠资格到手，董事会满意。', '', '');
    return evaluate('前四（欧冠资格）', false, position > 9, 40, '', '欧冠资格没拿到，但赛季还没到失败的程度。', '联赛排名远低于预期，董事会失去耐心。');
  }

  if (strength >= 74) {
    if (position <= 6) return evaluate('欧战资格', true, false, 30, '拿到欧战席位，超出董事会预期。', '', '');
    return evaluate('欧战资格', false, position > 13, 30, '', '欧战没进，但中游位置可以接受。', '球队一路下滑，董事会决定换帅。');
  }

  if (strength >= 69) {
    const passed = position >= 7 && position <= 14;
    return evaluate('稳居中游', passed, position > 17, 25, '稳稳待在中游，完成目标。', '偏离中游，但还不至于下课。', '直接掉进降级区，董事会无法接受。');
  }

  const passed = position <= 17;
  return evaluate('保级', passed, position >= 18, 35, '保级成功，这就是本赛季的全部意义。', '', '球队降级，董事会宣布解雇你。');
}
