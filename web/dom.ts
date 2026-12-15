import type { Team } from '../src/domain/types.ts';

/** 创建 DOM 节点的选项 */
export type Options = {
  class?: string;
  text?: string;
  style?: Partial<CSSStyleDeclaration>;
  on?: Record<string, EventListener>;
  dataset?: Record<string, string>;
};

/** 极简 DOM 构造器 */
export function h(tag: string, options: Options = {}, children: (Node | string)[] = []): HTMLElement {
  const node = document.createElement(tag);
  if (options.class) node.className = options.class;
  if (options.text !== undefined) node.textContent = options.text;
  if (options.style) Object.assign(node.style, options.style);
  if (options.on) {
    for (const [key, handler] of Object.entries(options.on)) node.addEventListener(key, handler);
  }
  if (options.dataset) {
    for (const [key, value] of Object.entries(options.dataset)) node.dataset[key] = value;
  }
  for (const child of children) node.append(child);
  return node;
}

export function toast(message: string): void {
  const node = h('div', { class: 'toast', text: message });
  document.body.append(node);
  setTimeout(() => node.remove(), 2200);
}

export function badge(team: Team, size = 38): HTMLElement {
  const node = h('div', { class: 'badge' }, [team.short.slice(0, 2)]);
  node.style.width = `${size}px`;
  node.style.height = `${size}px`;
  node.style.background = `linear-gradient(135deg, ${team.colors[0]}, ${team.colors[1]})`;
  node.style.fontSize = `${Math.round(size * 0.34)}px`;
  return node;
}
