import { Copy } from './Copy';

export function ProjectIntro() {
  return (
    <section id="intro" className="lr-intro">
      <div className="container">
        <Copy mode="slide" stagger={0.08}>
          <h2 className="h1 lr-intro-heading">
            LuaRepaks is a .NET 8 WPF desktop launcher for Steam manifests and FitGirl Repacks. Matte obsidian UI, built-in torrent queue, zero bloat.
          </h2>
        </Copy>
      </div>
    </section>
  );
}
