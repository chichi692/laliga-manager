import type { MatchScene, PitchPoint } from '../src/domain/types.ts';

/**
 * 2D 战术板：画球场、球员、球路，并做关键镜头的动画。
 * 纯 Canvas，无依赖。
 */

const DPR = Math.min(2, window.devicePixelRatio || 1);

export interface PitchView {
  canvas: HTMLCanvasElement;
  width: number;
  height: number;
}

export function setupCanvas(canvas: HTMLCanvasElement): PitchView {
  const rect = canvas.getBoundingClientRect();
  const width = Math.max(300, Math.round(rect.width));
  const height = Math.round(width * 0.62);
  canvas.width = Math.round(width * DPR);
  canvas.height = Math.round(height * DPR);
  canvas.style.height = `${height}px`;
  return { canvas, width, height };
}

function context(view: PitchView): CanvasRenderingContext2D {
  const ctx = view.canvas.getContext('2d');
  if (!ctx) throw new Error('浏览器不支持 Canvas');
  ctx.setTransform(DPR, 0, 0, DPR, 0, 0);
  return ctx;
}

export function drawPitch(view: PitchView): void {
  const ctx = context(view);
  const { width, height } = view;

  ctx.clearRect(0, 0, width, height);

  // 草皮 + 条纹
  ctx.fillStyle = '#1f6b3a';
  ctx.fillRect(0, 0, width, height);
  const stripes = 12;
  for (let i = 0; i < stripes; i++) {
    if (i % 2 === 0) continue;
    ctx.fillStyle = 'rgba(255,255,255,0.035)';
    ctx.fillRect((width / stripes) * i, 0, width / stripes, height);
  }

  // 白线
  ctx.strokeStyle = 'rgba(255,255,255,0.55)';
  ctx.lineWidth = 1.5;
  const pad = 18;
  ctx.strokeRect(pad, pad, width - pad * 2, height - pad * 2);

  ctx.beginPath();
  ctx.moveTo(width / 2, pad);
  ctx.lineTo(width / 2, height - pad);
  ctx.stroke();

  ctx.beginPath();
  ctx.arc(width / 2, height / 2, height * 0.13, 0, Math.PI * 2);
  ctx.stroke();

  ctx.beginPath();
  ctx.arc(width / 2, height / 2, 4, 0, Math.PI * 2);
  ctx.fillStyle = 'rgba(255,255,255,0.55)';
  ctx.fill();

  // 禁区
  const boxW = width * 0.16;
  const boxH = height * 0.44;
  ctx.strokeRect(pad, height / 2 - boxH / 2, boxW, boxH);
  ctx.strokeRect(width - pad - boxW, height / 2 - boxH / 2, boxW, boxH);

  // 小禁区
  const smallW = width * 0.06;
  const smallH = height * 0.2;
  ctx.strokeRect(pad, height / 2 - smallH / 2, smallW, smallH);
  ctx.strokeRect(width - pad - smallW, height / 2 - smallH / 2, smallW, smallH);

  // 球门
  const goalH = height * 0.12;
  ctx.strokeStyle = 'rgba(255,255,255,0.85)';
  ctx.lineWidth = 3;
  ctx.beginPath();
  ctx.moveTo(pad, height / 2 - goalH / 2);
  ctx.lineTo(pad - 10, height / 2 - goalH / 2);
  ctx.lineTo(pad - 10, height / 2 + goalH / 2);
  ctx.lineTo(pad, height / 2 + goalH / 2);
  ctx.stroke();
  ctx.beginPath();
  ctx.moveTo(width - pad, height / 2 - goalH / 2);
  ctx.lineTo(width - pad + 10, height / 2 - goalH / 2);
  ctx.lineTo(width - pad + 10, height / 2 + goalH / 2);
  ctx.lineTo(width - pad, height / 2 + goalH / 2);
  ctx.stroke();
}

function pointToPixel(view: PitchView, point: PitchPoint): { x: number; y: number } {
  const pad = 18;
  return {
    x: pad + point.x * (view.width - pad * 2),
    y: pad + point.y * (view.height - pad * 2),
  };
}

const ROLE_COLOR: Record<string, string> = {
  attacker: '#facc15',
  defender: '#e2e8f0',
  keeper: '#38bdf8',
};

export function drawScene(view: PitchView, scene: MatchScene, ball: PitchPoint): void {
  drawPitch(view);
  const ctx = context(view);
  const fallback: PitchPoint = { x: 0.5, y: 0.5 };
  const path = scene.ballPath ?? [];

  for (const player of scene.players) {
    const p = pointToPixel(view, player);
    const color = ROLE_COLOR[player.role] ?? '#e2e8f0';
    const radius = player.role === 'keeper' ? 10 : 8;

    ctx.beginPath();
    ctx.arc(p.x, p.y, radius, 0, Math.PI * 2);
    ctx.fillStyle = color;
    ctx.fill();
    ctx.lineWidth = 1.5;
    ctx.strokeStyle = 'rgba(0,0,0,0.45)';
    ctx.stroke();
  }

  // 球路虚线
  if (path.length > 0) {
    ctx.beginPath();
    const start = pointToPixel(view, path[0] ?? fallback);
    ctx.moveTo(start.x, start.y);
    for (let i = 1; i < path.length; i++) {
      const p = pointToPixel(view, path[i] ?? fallback);
      ctx.lineTo(p.x, p.y);
    }
    ctx.setLineDash([6, 6]);
    ctx.strokeStyle = 'rgba(255,255,255,0.45)';
    ctx.lineWidth = 1.5;
    ctx.stroke();
    ctx.setLineDash([]);
  }

  // 球
  const bp = pointToPixel(view, ball ?? path[0] ?? fallback);
  ctx.beginPath();
  ctx.arc(bp.x, bp.y, 5.5, 0, Math.PI * 2);
  ctx.fillStyle = '#ffffff';
  ctx.shadowColor = 'rgba(0,0,0,0.5)';
  ctx.shadowBlur = 6;
  ctx.fill();
  ctx.shadowBlur = 0;
}

function lerp(a: PitchPoint, b: PitchPoint, t: number): PitchPoint {
  const eased = t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
  return { x: a.x + (b.x - a.x) * eased, y: a.y + (b.y - a.y) * eased };
}

/** 播放镜头动画，返回一个在动画结束时 resolve 的 Promise。 */
export function playScene(canvas: HTMLCanvasElement, scene: MatchScene): Promise<void> {
  // 没有有效球路时直接跳过，避免画出 undefined
  if (!scene.ballPath || scene.ballPath.length < 2) {
    return Promise.resolve();
  }

  const view = setupCanvas(canvas);
  drawScene(view, scene, scene.ballPath[0]);

  return new Promise((resolve) => {
    const segmentMs = 320;
    const total = (scene.ballPath.length - 1) * segmentMs;
    const startedAt = performance.now();
    const lastSegment = scene.ballPath.length - 2;
    let lastFrame = 0;

    const frame = (now: number): void => {
      // rAF 的时间戳可能略早于开始时间，必须钳住，否则 segment 会变成 -1
      const elapsed = Math.max(0, now - startedAt);
      const clamped = Math.min(elapsed, total);
      const segment = Math.min(lastSegment, Math.max(0, Math.floor(clamped / segmentMs)));
      const local = Math.min(1, Math.max(0, (clamped - segment * segmentMs) / segmentMs));
      const from = scene.ballPath[segment] ?? scene.ballPath[0];
      const to = scene.ballPath[segment + 1] ?? scene.ballPath[scene.ballPath.length - 1];
      const ball = lerp(from, to, local);

      if (now - lastFrame > 16) {
        drawScene(view, scene, ball);
        lastFrame = now;
      }

      if (elapsed < total) {
        requestAnimationFrame(frame);
      } else {
        drawScene(view, scene, scene.ballPath[scene.ballPath.length - 1]);
        setTimeout(resolve, 450);
      }
    };

    requestAnimationFrame(frame);
  });
}
