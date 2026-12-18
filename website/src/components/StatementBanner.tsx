import { DitherImage } from '../shaders/DitherImage';
import { Copy } from './Copy';

export function StatementBanner() {
  return (
    <section id="banner" className="lr-statement-banner">
      <div className="lr-statement-bg">
        <DitherImage
          src="/images/banner.jpg"
          alt="Sculptural LuaRepaks titanium repack vault cube inside a hexagonal cradle beside a matte game controller, rendered with animated emerald Bayer dithering"
          darkColor="#09944f"
          lightColor="#f3fbf6"
          pixelSize={2}
          matrixSize={4}
          gamma={1.08}
          lumaLift={0.01}
          biasNoiseScale={2.7}
          biasNoiseSpeed={0.55}
          biasStrength={0.95}
          trackWindowPointer
        />
      </div>

      <div className="container lr-statement-content">
        <Copy mode="slide" stagger={0.08} className="lr-statement-title-wrap">
          <h4 className="h6 lr-statement-title">
            LuaRepaks is free to run locally.
          </h4>
        </Copy>

        <Copy mode="slide" stagger={0.08} className="lr-statement-copy-wrap">
          <h4 className="h6 lr-statement-copy">
            Ships as one portable app. .NET 8 win-x64.
          </h4>
        </Copy>
      </div>
    </section>
  );
}
